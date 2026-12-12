using System.ComponentModel;
using Hangfire;
using SavePoint.Common.Dtos.Steam;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    public interface ISteamLibraryService
    {
        /// <summary>The user's Steam library on SavePoint, most recently played first.</summary>
        Task<List<SteamLibraryEntryDto>> GetLibraryAsync(string userId);

        /// <summary>
        /// Makes the user's Steam library match <paramref name="owned"/>: catalogue games are added or get
        /// fresh playtime, games no longer owned are dropped. Owned games SavePoint doesn't have yet are
        /// handed to <see cref="ImportMissingGamesAsync"/> in the background.
        /// </summary>
        Task<SteamImportResultDto> ImportOwnedGamesAsync(string userId, IReadOnlyCollection<SteamOwnedGame> owned);

        /// <summary>
        /// Background job: imports the games behind these app ids (IGDB first, then Steam's store data)
        /// and adds them to the user's Steam library.
        /// </summary>
        [Queue("import")]
        [AutomaticRetry(Attempts = 2)]
        [DisplayName("Import missing Steam games for a user")]
        Task ImportMissingGamesAsync(string userId, SteamOwnedGame[] games);

        /// <summary>Removes the user's Steam library (on unlink).</summary>
        Task ClearLibraryAsync(string userId);

        /// <summary>
        /// Background job: reads achievement counts from Steam for library games not checked yet or played
        /// since the last check. Queued after each import and after missing games are added.
        /// </summary>
        [Queue("import")]
        [AutomaticRetry(Attempts = 1)]
        [DisplayName("Refresh Steam achievement counts for a user")]
        Task RefreshAchievementsAsync(string userId);

        /// <summary>The user's playtime and achievements for one game, read live from Steam. Null if not linked.</summary>
        Task<SteamGameStatsDto?> GetGameStatsAsync(string userId, Guid gameId, CancellationToken ct = default);
    }
}
