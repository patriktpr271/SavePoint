using SavePoint.Entities.Psn;

namespace SavePoint.DAL.Repositories.Interfaces
{
    /// <summary>The PSN fields stored on a user.</summary>
    public record PsnUserLink(
        string AccountId,
        string? OnlineId,
        string? AvatarUrl,
        DateTime? LastImportAt,
        bool TrophiesVisible,
        bool HistoryVisible,
        string? TrophySummaryJson);

    public interface IPsnLibraryRepository
    {
        /// <summary>The user's rows with their game and titles.</summary>
        Task<List<PsnLibraryGame>> GetForUserAsync(string userId);

        /// <summary>Only while the user is still linked to accountId: a conditional update of the user row (stamping PsnLastImportAt) inside the transaction is the check and holds the row lock until commit; false and nothing written otherwise. Upserts rows by NpCommunicationId, else by any TitleId; deletes rows not present. One transaction.</summary>
        Task<bool> ReplaceForUserAsync(string userId, string accountId, IReadOnlyCollection<PsnLibraryGame> rows);

        Task DeleteForUserAsync(string userId);

        Task<List<PsnLibraryGame>> GetRowsForGameAsync(string userId, Guid gameId);

        Task<(string? AccountId, DateTime? LastImportAt)> GetLinkAsync(string userId);

        /// <summary>The user's stored PSN fields; null when not linked.</summary>
        Task<PsnUserLink?> GetStatusAsync(string userId);

        /// <summary>Stores the link on the user (the previous import time is cleared).</summary>
        Task SetLinkAsync(string userId, PsnUserLink link);

        /// <summary>Clears every PSN field on the user (not the library rows).</summary>
        Task ClearLinkAsync(string userId);

        /// <summary>Stores an import's outcome, only while the user is still linked to this account. False when it no longer is.</summary>
        /// <summary>Points still-unmatched rows of this user at catalogue games (row id → game id).</summary>
        Task<int> SetGameIdsAsync(string userId, IReadOnlyDictionary<Guid, Guid> gameIdByRowId);

        Task<bool> SetImportResultAsync(string userId, string accountId, DateTime importedAt, bool trophiesVisible, bool historyVisible, string? trophySummaryJson);
    }
}
