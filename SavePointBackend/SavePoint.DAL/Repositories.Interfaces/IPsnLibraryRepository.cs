using SavePoint.Entities.Psn;

namespace SavePoint.DAL.Repositories.Interfaces
{
    public interface IPsnLibraryRepository
    {
        /// <summary>The user's rows with their game and titles.</summary>
        Task<List<PsnLibraryGame>> GetForUserAsync(string userId);

        /// <summary>Upserts rows by NpCommunicationId, else by any TitleId; deletes rows not present. One transaction.</summary>
        Task ReplaceForUserAsync(string userId, IReadOnlyCollection<PsnLibraryGame> rows);

        Task DeleteForUserAsync(string userId);

        Task<List<PsnLibraryGame>> GetRowsForGameAsync(string userId, Guid gameId);

        Task<(string? AccountId, DateTime? LastImportAt)> GetLinkAsync(string userId);
    }
}
