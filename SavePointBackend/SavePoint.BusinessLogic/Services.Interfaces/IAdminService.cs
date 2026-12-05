using SavePoint.Common.Dtos.Admin;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
    /// <summary>
    /// User management for administrators. Every method takes the id of the admin
    /// performing the action so that admins cannot lock themselves out.
    /// </summary>
    public interface IAdminService
    {
        Task<AdminOverviewDto> GetOverviewAsync();

        Task<AdminUserPageDto> GetUsersAsync(AdminUserQuery query);

        Task<AdminUserDto> SetAdminAsync(string userId, bool isAdmin, string actingUserId);

        Task<AdminUserDto> SuspendAsync(string userId, string actingUserId);

        Task<AdminUserDto> RestoreAsync(string userId, string actingUserId);

        Task DeleteAsync(string userId, string actingUserId);

        Task<AdminAuditPageDto> GetAuditLogAsync(int page, int pageSize);
    }
}
