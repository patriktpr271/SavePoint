using Microsoft.AspNetCore.Identity;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Admin;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Admin;
using SavePoint.Entities.Users;

namespace SavePoint.BusinessLogic.Services
{
    public class AdminService : IAdminService
    {
        public const string AdminRole = "Admin";
        private const int RecentImportCount = 5;

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IAdminRepository _adminRepository;

        public AdminService(UserManager<ApplicationUser> userManager, IAdminRepository adminRepository)
        {
            _userManager = userManager;
            _adminRepository = adminRepository;
        }

        public Task<AdminOverviewDto> GetOverviewAsync() =>
            _adminRepository.GetOverviewAsync(AdminRole, RecentImportCount);

        public Task<AdminUserPageDto> GetUsersAsync(AdminUserQuery query) =>
            _adminRepository.GetUsersAsync(query, AdminRole);

        public async Task<AdminUserDto> SetAdminAsync(string userId, bool isAdmin, string actingUserId)
        {
            var user = await FindUserAsync(userId);
            var hasRole = await _userManager.IsInRoleAsync(user, AdminRole);

            if (isAdmin && !hasRole)
            {
                if (await IsSuspendedAsync(user))
                {
                    throw new BusinessException("Restore this account before making it an admin.");
                }

                EnsureSucceeded(await _userManager.AddToRoleAsync(user, AdminRole));
                await AuditAsync(actingUserId, AdminAuditActions.GrantAdmin, user);
            }
            else if (!isAdmin && hasRole)
            {
                if (user.Id == actingUserId)
                {
                    throw new BusinessException("You can't remove your own admin access.");
                }

                EnsureSucceeded(await _userManager.RemoveFromRoleAsync(user, AdminRole));
                await AuditAsync(actingUserId, AdminAuditActions.RevokeAdmin, user);
            }

            // The role is read from the sign-in cookie, so a new stamp makes it apply on the next request.
            await _userManager.UpdateSecurityStampAsync(user);
            return await ReloadAsync(user.Id);
        }

        public async Task<AdminUserDto> SuspendAsync(string userId, string actingUserId)
        {
            var user = await FindUserAsync(userId);

            if (user.Id == actingUserId)
            {
                throw new BusinessException("You can't suspend your own account.");
            }

            if (await _userManager.IsInRoleAsync(user, AdminRole))
            {
                throw new BusinessException("Remove admin access before suspending this account.");
            }

            EnsureSucceeded(await _userManager.SetLockoutEnabledAsync(user, true));
            EnsureSucceeded(await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue));
            // Signs the user out everywhere: their cookie no longer matches the stored stamp.
            await _userManager.UpdateSecurityStampAsync(user);
            await AuditAsync(actingUserId, AdminAuditActions.Suspend, user);

            return await ReloadAsync(user.Id);
        }

        public async Task<AdminUserDto> RestoreAsync(string userId, string actingUserId)
        {
            var user = await FindUserAsync(userId);

            EnsureSucceeded(await _userManager.SetLockoutEndDateAsync(user, null));
            EnsureSucceeded(await _userManager.ResetAccessFailedCountAsync(user));
            await AuditAsync(actingUserId, AdminAuditActions.Restore, user);

            return await ReloadAsync(user.Id);
        }

        public async Task DeleteAsync(string userId, string actingUserId)
        {
            var user = await FindUserAsync(userId);

            if (user.Id == actingUserId)
            {
                throw new BusinessException("You can't delete your own account from the admin area.");
            }

            if (await _userManager.IsInRoleAsync(user, AdminRole))
            {
                throw new BusinessException("Remove admin access before deleting this account.");
            }

            // Reviews and lists are removed by cascade; votes are not, so clear them first.
            await _adminRepository.RemoveVotesByUserAsync(user.Id);
            EnsureSucceeded(await _userManager.DeleteAsync(user));
            await AuditAsync(actingUserId, AdminAuditActions.Delete, user);
        }

        public Task<AdminAuditPageDto> GetAuditLogAsync(int page, int pageSize) =>
            _adminRepository.GetAuditPageAsync(page, pageSize);

        /// <summary>Records an admin action after it succeeded. Names are copied so the entry outlives renames and deletions.</summary>
        private async Task AuditAsync(string actingUserId, string action, ApplicationUser target, string? details = null)
        {
            var actor = await _userManager.FindByIdAsync(actingUserId);
            await _adminRepository.AddAuditEntryAsync(new AdminAuditEntry
            {
                CreatedAt = DateTime.UtcNow,
                ActorUserId = actingUserId,
                ActorUserName = actor?.UserName ?? actingUserId,
                Action = action,
                TargetUserId = target.Id,
                TargetUserName = target.UserName,
                Details = details,
            });
        }

        private async Task<ApplicationUser> FindUserAsync(string userId) =>
            await _userManager.FindByIdAsync(userId) ?? throw new NotFoundException("User", userId);

        private async Task<bool> IsSuspendedAsync(ApplicationUser user) =>
            await _userManager.IsLockedOutAsync(user);

        private async Task<AdminUserDto> ReloadAsync(string userId) =>
            await _adminRepository.GetUserAsync(userId, AdminRole) ?? throw new NotFoundException("User", userId);

        private static void EnsureSucceeded(IdentityResult result)
        {
            if (!result.Succeeded)
            {
                throw new BusinessException(string.Join(" ", result.Errors.Select(e => e.Description)));
            }
        }
    }
}
