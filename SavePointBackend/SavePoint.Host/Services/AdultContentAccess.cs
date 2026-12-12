using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using SavePoint.Entities.Users;

namespace SavePoint.Host.Services
{
    /// <summary>
    /// Whether the current viewer sees adult games (Game.IsAdult): only signed-in users who turned on
    /// "Show adult games". Anonymous visitors never do.
    /// </summary>
    public static class AdultContentAccess
    {
        /// <summary>Error code of the 403 a hidden adult game's page returns.</summary>
        public const string AdultGameHiddenCode = "ADULT_GAME_HIDDEN";

        public static async Task<bool> ShowsAdultGamesAsync(this UserManager<ApplicationUser> userManager, ClaimsPrincipal principal)
        {
            if (principal.Identity?.IsAuthenticated != true)
                return false;
            var user = await userManager.GetUserAsync(principal);
            return user?.ShowAdultGames == true;
        }
    }
}
