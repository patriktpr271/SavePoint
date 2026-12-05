using SavePoint.Entities.Admin;
using SavePoint.Common.Dtos.Admin;

namespace SavePoint.DAL.Repositories.Interfaces
{
    /// <summary>
    /// Read models for the admin area and the clean-up that Identity cannot do on its own.
    /// </summary>
    public interface IAdminRepository
    {
        Task<AdminOverviewDto> GetOverviewAsync(string adminRoleName, int recentImportCount);

        Task<AdminUserPageDto> GetUsersAsync(AdminUserQuery query, string adminRoleName);

        Task<AdminUserDto?> GetUserAsync(string userId, string adminRoleName);

        /// <summary>
        /// Removes every list vote the user cast and recalculates the vote totals of the affected lists.
        /// Votes are not cascade-deleted with the user, so this has to run before the user is deleted.
        /// </summary>
        Task RemoveVotesByUserAsync(string userId);

        Task AddAuditEntryAsync(AdminAuditEntry entry);

        /// <summary>Newest first.</summary>
        Task<AdminAuditPageDto> GetAuditPageAsync(int page, int pageSize);
    }
}
