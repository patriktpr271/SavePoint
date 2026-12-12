using SavePoint.Entities.Steam;

namespace SavePoint.DAL.Repositories.Interfaces
{
    public interface ISteamLibraryRepository
    {
        /// <summary>The user's Steam library with each game loaded, most recently played first.</summary>
        Task<List<SteamLibraryGame>> GetForUserAsync(string userId);

        /// <summary>
        /// Adds new entries and updates playtime on existing ones (matched by game). With
        /// <paramref name="removeMissing"/>, entries not in <paramref name="entries"/> are deleted (games no
        /// longer owned). Returns how many entries are new.
        /// </summary>
        Task<int> SyncAsync(string userId, IReadOnlyCollection<SteamLibraryGame> entries, bool removeMissing);

        Task DeleteForUserAsync(string userId);

        /// <summary>The user's library entry for one game, if they own it.</summary>
        Task<SteamLibraryGame?> GetEntryAsync(string userId, Guid gameId);

        /// <summary>Stores achievement counts (unlocked, total) on the user's entries, by owned app id.</summary>
        Task SetAchievementCountsAsync(string userId, IReadOnlyDictionary<int, (int Unlocked, int Total)> countsByAppId);

        /// <summary>Whether the account still exists and still has a Steam account linked.</summary>
        Task<bool> IsLinkedAsync(string userId);

        /// <summary>The linked SteamID64, or null when not linked (or the account is gone).</summary>
        Task<string?> GetSteamIdAsync(string userId);
    }
}
