using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Psn;
using SavePoint.Entities.Users;
using SavePoint.Host.Configuration;

namespace SavePoint.Host.Controllers
{
    /// <summary>Linking a PlayStation account by online id and reading the imported PlayStation library.</summary>
    [ApiController]
    [Route("api/psn")]
    [Authorize]
    public class PsnController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IPsnLibraryService _psn;
        private readonly ILogger<PsnController> _logger;

        public PsnController(UserManager<ApplicationUser> userManager, IPsnLibraryService psn, ILogger<PsnController> logger)
        {
            _userManager = userManager;
            _psn = psn;
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<PsnStatusDto>> GetStatus()
        {
            var user = await CurrentUserAsync();
            return await _psn.GetStatusAsync(user.Id);
        }

        [HttpPost("link")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<ActionResult<PsnStatusDto>> Link([FromBody] PsnLinkRequestDto request)
        {
            var user = await CurrentUserAsync();
            var outcome = await _psn.LinkAsync(user.Id, request.OnlineId);
            switch (outcome)
            {
                case PsnLinkOutcome.Linked:
                    _logger.LogInformation("User {UserId} linked a PlayStation account", user.Id);
                    return await _psn.GetStatusAsync(user.Id);
                case PsnLinkOutcome.NotFound:
                    return NotFound(new { message = "No PlayStation account with that name." });
                case PsnLinkOutcome.Private:
                    return Conflict(new { message = "Trophies and game history are both private. Set them to Anyone in PlayStation privacy settings." });
                default:
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "PlayStation isn't available right now." });
            }
        }

        [HttpDelete("link")]
        public async Task<IActionResult> Unlink()
        {
            var user = await CurrentUserAsync();
            await _psn.UnlinkAsync(user.Id);
            return NoContent();
        }

        [HttpPost("import")]
        [EnableRateLimiting(HostingConfiguration.AuthRateLimitPolicy)]
        public async Task<IActionResult> Import()
        {
            var user = await CurrentUserAsync();
            if (!await _psn.RequestImportAsync(user.Id))
                return StatusCode(StatusCodes.Status429TooManyRequests, new { message = "You can refresh once every 10 minutes." });
            return Accepted();
        }

        [HttpGet("library")]
        public async Task<ActionResult<List<PsnLibraryCardDto>>> GetLibrary()
        {
            var user = await CurrentUserAsync();
            return await _psn.GetLibraryAsync(user.Id);
        }

        [HttpGet("games/{gameId:guid}")]
        public async Task<ActionResult<PsnGameTrophiesDto>> GetGameTrophies(Guid gameId, CancellationToken ct)
        {
            var user = await CurrentUserAsync();
            return await _psn.GetGameTrophiesAsync(user.Id, gameId, ct);
        }

        private async Task<ApplicationUser> CurrentUserAsync() =>
            await _userManager.GetUserAsync(User) ?? throw new UnauthorizedAccessException();
    }
}
