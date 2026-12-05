using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Users;
using SavePoint.Host.Configuration;
using SavePoint.Host.Services.Steam;

namespace SavePoint.Host.Controllers
{
    /// <summary>
    /// Linking a Steam account ("Sign in through Steam") and importing its games into the
    /// "Steam library" list. Starting games happens in the browser with steam:// links.
    /// </summary>
    [ApiController]
    [Route("api/steam")]
    [Authorize]
    public class SteamController : ControllerBase
    {
        private const string CallbackPath = "/api/steam/link/callback";
        private const string ProfilePath = "/profile";
        private static readonly TimeSpan LinkStateLifetime = TimeSpan.FromMinutes(10);

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SteamClient _steam;
        private readonly SteamOptions _steamOptions;
        private readonly ISteamLibraryService _library;
        private readonly IUserListRepository _lists;
        private readonly AccountOptions _account;
        private readonly ITimeLimitedDataProtector _stateProtector;
        private readonly ILogger<SteamController> _logger;

        public SteamController(UserManager<ApplicationUser> userManager, SteamClient steam, SteamOptions steamOptions,
            ISteamLibraryService library, IUserListRepository lists, AccountOptions account,
            IDataProtectionProvider dataProtection, ILogger<SteamController> logger)
        {
            _userManager = userManager;
            _steam = steam;
            _steamOptions = steamOptions;
            _library = library;
            _lists = lists;
            _account = account;
            _stateProtector = dataProtection.CreateProtector("SavePoint.SteamLink").ToTimeLimitedDataProtector();
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<SteamStatusDto>> GetStatus()
        {
            var user = await CurrentUserAsync();
            var list = user.SteamId == null ? null
                : await _lists.GetUserDefaultListAsync(user.Id, UserListService.SteamLibraryListType);
            return new SteamStatusDto
            {
                Linked = user.SteamId != null,
                SteamId = user.SteamId,
                ProfileUrl = user.SteamId == null ? null : $"https://steamcommunity.com/profiles/{user.SteamId}",
                LastImportAt = user.SteamLastImportAt,
                LibraryListId = list?.Id,
                ImportAvailable = _steamOptions.ImportAvailable,
            };
        }

        /// <summary>
        /// Step 1: the browser goes here (a normal navigation, not fetch) and is sent on to Steam's sign-in page.
        /// The state ties Steam's answer to this account and expires after 10 minutes.
        /// </summary>
        [HttpGet("link")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public IActionResult StartLink()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var state = _stateProtector.Protect(userId, LinkStateLifetime);
            return Redirect(SteamClient.BuildLoginUrl(ReturnToUrl(state), BaseUrl()));
        }

        /// <summary>Step 2: Steam sends the browser back here. Ends on the profile page with ?steam=... saying how it went.</summary>
        [HttpGet("link/callback")]
        [AllowAnonymous] // answers with a redirect either way, never a 401 page
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<IActionResult> LinkCallback([FromQuery] string? state, CancellationToken ct)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return BackToProfile("signed-out");

            string stateUserId;
            try
            {
                stateUserId = _stateProtector.Unprotect(state ?? string.Empty);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return BackToProfile("expired");
            }
            if (stateUserId != userId)
                return BackToProfile("expired");

            if (Request.Query["openid.mode"] == "cancel")
                return BackToProfile("cancelled");

            var openIdParams = Request.Query
                .Where(q => q.Key.StartsWith("openid.", StringComparison.Ordinal))
                .ToDictionary(q => q.Key, q => q.Value.ToString());

            string? steamId;
            try
            {
                steamId = await _steam.VerifyAsync(openIdParams, ReturnToUrl(state!), ct);
            }
            catch (SteamUnavailableException ex)
            {
                _logger.LogWarning(ex, "Steam sign-in check failed");
                return BackToProfile("unavailable");
            }
            if (steamId == null)
                return BackToProfile("failed");

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return BackToProfile("signed-out");

            if (user.SteamId == steamId)
                return BackToProfile("linked");

            if (await _userManager.Users.AnyAsync(u => u.SteamId == steamId && u.Id != userId, ct))
                return BackToProfile("taken");

            user.SteamId = steamId;
            user.SteamLastImportAt = null;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                // Lost a race with another account linking the same Steam account (unique index).
                _logger.LogWarning("Linking Steam account failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
                return BackToProfile("taken");
            }

            _logger.LogInformation("User {UserId} linked a Steam account", userId);
            return BackToProfile("linked");
        }

        /// <summary>Removes the link. The "Steam library" list and its games stay.</summary>
        [HttpDelete("link")]
        public async Task<IActionResult> Unlink()
        {
            var user = await CurrentUserAsync();
            if (user.SteamId == null)
                return NoContent();

            user.SteamId = null;
            user.SteamLastImportAt = null;
            await _userManager.UpdateAsync(user);
            return NoContent();
        }

        /// <summary>Reads the linked account's games from Steam and adds the ones SavePoint knows to the "Steam library" list.</summary>
        [HttpPost("import")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<SteamImportResultDto>> Import(CancellationToken ct)
        {
            var user = await CurrentUserAsync();
            if (user.SteamId == null)
                return BadRequest(new { message = "Link your Steam account first." });

            IReadOnlyList<int>? appIds;
            try
            {
                appIds = await _steam.GetOwnedAppIdsAsync(user.SteamId, ct);
            }
            catch (SteamUnavailableException ex)
            {
                _logger.LogWarning(ex, "Reading a Steam library failed");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = ex.Message });
            }

            if (appIds == null)
            {
                return BadRequest(new
                {
                    message = "Steam keeps this library private. In Steam, open your profile's Privacy Settings, " +
                              "set \"Game details\" to Public, then import again.",
                    errorCode = "STEAM_LIBRARY_PRIVATE",
                });
            }

            var result = await _library.ImportOwnedGamesAsync(user.Id, appIds);

            user.SteamLastImportAt = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);
            return result;
        }

        private async Task<ApplicationUser> CurrentUserAsync() =>
            await _userManager.GetUserAsync(User) ?? throw new UnauthorizedAccessException();

        /// <summary>The site's address: App:PublicUrl when set (production), otherwise the address this request came to.</summary>
        private string BaseUrl() =>
            Uri.TryCreate(_account.PublicUrl, UriKind.Absolute, out var publicUrl)
                ? publicUrl.GetLeftPart(UriPartial.Authority)
                : $"{Request.Scheme}://{Request.Host}";

        // Data-protection output is base64url, so it goes into the query as is.
        private string ReturnToUrl(string state) => $"{BaseUrl()}{CallbackPath}?state={state}";

        private RedirectResult BackToProfile(string outcome) => Redirect($"{BaseUrl()}{ProfilePath}?steam={outcome}");
    }
}
