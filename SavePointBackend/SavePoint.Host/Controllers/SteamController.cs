using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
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
        private const string LibraryPath = "/steam";
        private static readonly TimeSpan LinkStateLifetime = TimeSpan.FromMinutes(10);

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SteamClient _steam;
        private readonly SteamOptions _steamOptions;
        private readonly ISteamLibraryService _library;
        private readonly AccountOptions _account;
        private readonly ITimeLimitedDataProtector _stateProtector;
        private readonly ILogger<SteamController> _logger;

        public SteamController(UserManager<ApplicationUser> userManager, SteamClient steam, SteamOptions steamOptions,
            ISteamLibraryService library, AccountOptions account,
            IDataProtectionProvider dataProtection, ILogger<SteamController> logger)
        {
            _userManager = userManager;
            _steam = steam;
            _steamOptions = steamOptions;
            _library = library;
            _account = account;
            _stateProtector = dataProtection.CreateProtector("SavePoint.SteamLink").ToTimeLimitedDataProtector();
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<SteamStatusDto>> GetStatus()
        {
            var user = await CurrentUserAsync();
            return new SteamStatusDto
            {
                Linked = user.SteamId != null,
                SteamId = user.SteamId,
                ProfileUrl = user.SteamId == null ? null : $"https://steamcommunity.com/profiles/{user.SteamId}",
                LastImportAt = user.SteamLastImportAt,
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

        /// <summary>Step 2: Steam sends the browser back here. Ends on the Steam library page with ?steam=... saying how it went.</summary>
        [HttpGet("link/callback")]
        [AllowAnonymous] // answers with a redirect either way, never a 401 page
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<IActionResult> LinkCallback([FromQuery] string? state, CancellationToken ct)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId == null)
                return BackToLibrary("signed-out");

            string stateUserId;
            try
            {
                stateUserId = _stateProtector.Unprotect(state ?? string.Empty);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return BackToLibrary("expired");
            }
            if (stateUserId != userId)
                return BackToLibrary("expired");

            if (Request.Query["openid.mode"] == "cancel")
                return BackToLibrary("cancelled");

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
                return BackToLibrary("unavailable");
            }
            if (steamId == null)
                return BackToLibrary("failed");

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
                return BackToLibrary("signed-out");

            if (user.SteamId == steamId)
                return BackToLibrary("linked");

            if (await _userManager.Users.AnyAsync(u => u.SteamId == steamId && u.Id != userId, ct))
                return BackToLibrary("taken");

            user.SteamId = steamId;
            user.SteamLastImportAt = null;
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                // Lost a race with another account linking the same Steam account (unique index).
                _logger.LogWarning("Linking Steam account failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
                return BackToLibrary("taken");
            }

            _logger.LogInformation("User {UserId} linked a Steam account", userId);
            return BackToLibrary("linked");
        }

        /// <summary>The signed-in user's Steam library on SavePoint, most recently played first.</summary>
        [HttpGet("library")]
        public async Task<ActionResult<List<SteamLibraryEntryDto>>> GetLibrary()
        {
            var user = await CurrentUserAsync();
            if (user.SteamId == null)
                return new List<SteamLibraryEntryDto>();
            return await _library.GetLibraryAsync(user.Id);
        }

        /// <summary>
        /// The user's Steam stats for one game (playtime and achievements, read live from Steam).
        /// { inLibrary: false } when Steam isn't linked or they don't own it.
        /// </summary>
        [HttpGet("games/{gameId:guid}")]
        public async Task<ActionResult<SteamGameStatsDto>> GetGameStats(Guid gameId, CancellationToken ct)
        {
            var user = await CurrentUserAsync();
            var stats = await _library.GetGameStatsAsync(user.Id, gameId, ct);
            return stats ?? new SteamGameStatsDto { InLibrary = false };
        }

        /// <summary>Removes the link and the imported library.</summary>
        [HttpDelete("link")]
        public async Task<IActionResult> Unlink()
        {
            var user = await CurrentUserAsync();
            if (user.SteamId == null)
                return NoContent();

            user.SteamId = null;
            user.SteamLastImportAt = null;
            await _userManager.UpdateAsync(user);
            await _library.ClearLibraryAsync(user.Id);
            return NoContent();
        }

        /// <summary>Reads the linked account's games from Steam and brings the user's Steam library on SavePoint up to date.</summary>
        [HttpPost("import")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<SteamImportResultDto>> Import(CancellationToken ct)
        {
            var user = await CurrentUserAsync();
            if (user.SteamId == null)
                return BadRequest(new { message = "Link your Steam account first." });

            IReadOnlyList<SteamOwnedGame>? owned;
            try
            {
                owned = await _steam.GetOwnedGamesAsync(user.SteamId, ct);
            }
            catch (SteamUnavailableException ex)
            {
                _logger.LogWarning(ex, "Reading a Steam library failed");
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = ex.Message });
            }

            if (owned == null)
            {
                return BadRequest(new
                {
                    message = "Steam keeps this library private. In Steam, open your profile's Privacy Settings, " +
                              "set \"Game details\" to Public, then import again.",
                    errorCode = "STEAM_LIBRARY_PRIVATE",
                });
            }

            var result = await _library.ImportOwnedGamesAsync(user.Id, owned);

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

        private RedirectResult BackToLibrary(string outcome) => Redirect($"{BaseUrl()}{LibraryPath}?steam={outcome}");
    }
}
