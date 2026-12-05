using System.ComponentModel;
using Hangfire;
using SavePoint.Common.Dtos.Steam;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public interface ISteamLibraryService
    {
        /// <summary>
        /// Adds the catalogue games among <paramref name="ownedAppIds"/> to the user's "Steam library" list.
        /// Only adds: games no longer owned stay until the user removes them. Games SavePoint doesn't have
        /// yet are handed to <see cref="ImportMissingGamesAsync"/> in the background.
        /// </summary>
        Task<SteamImportResultDto> ImportOwnedGamesAsync(string userId, IReadOnlyCollection<int> ownedAppIds);

        /// <summary>
        /// Background job: imports the IGDB games behind these Steam app ids (outside the catalogue's
        /// mainstream filter) and adds them to the user's "Steam library" list.
        /// </summary>
        [Queue("import")]
        [AutomaticRetry(Attempts = 2)]
        [DisplayName("Import missing Steam games for a user")]
        Task ImportMissingGamesAsync(string userId, int[] steamAppIds);
    }
}
