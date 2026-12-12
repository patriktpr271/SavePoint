using SavePoint.Entities.Admin;
using SavePoint.Entities.Lists;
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

        /// <summary>Lists with open reports, most open reports first, then the most recently reported.</summary>
        Task<AdminListPageDto> GetReportedListsAsync(int page, int pageSize);

        /// <summary>All lists, built-in ones included, newest first.</summary>
        Task<AdminListPageDto> GetListsAsync(AdminListQuery query);

        /// <summary>Lists the content check flagged, newest first.</summary>
        Task<AdminListPageDto> GetFlaggedListsAsync(int page, int pageSize);

        /// <summary>Clears the content check's flag after an admin reviewed the list. Returns false if it wasn't flagged.</summary>
        Task<bool> ClearModerationFlagAsync(Guid listId);

        /// <summary>How many lists have at least one open report (the overview's badge count).</summary>
        Task<int> CountListsWithOpenReportsAsync();

        /// <summary>Open reports on one list, newest first.</summary>
        Task<List<AdminListReportDto>> GetOpenReportsAsync(Guid listId);

        Task<UserList?> GetListWithOwnerAsync(Guid listId);

        /// <summary>Deletes the list; its items, votes and reports go by cascade.</summary>
        Task DeleteListAsync(Guid listId);

        /// <summary>Marks the list's open reports resolved and returns how many there were.</summary>
        Task<int> ResolveOpenReportsAsync(Guid listId);

        /// <summary>Reports don't cascade from the reporter, so clear them before deleting a user.</summary>
        Task RemoveReportsByUserAsync(string userId);
    }
}
