using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Users;

namespace SavePoint.Host.Services
{
    /// <summary>
    /// Hangfire job: deletes accounts whose email address was never confirmed, 48 hours after sign-up,
    /// so fake sign-ups don't pile up and their names become free again.
    /// </summary>
    public class AccountCleanupJob
    {
        public const string RecurringJobId = "delete-unconfirmed-accounts";
        public static readonly TimeSpan MaxAge = TimeSpan.FromHours(48);
        private const int BatchSize = 500;

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IAdminRepository _adminRepository;
        private readonly IdentityOptions _identityOptions;
        private readonly ILogger<AccountCleanupJob> _logger;

        public AccountCleanupJob(UserManager<ApplicationUser> userManager, IAdminRepository adminRepository,
            IOptions<IdentityOptions> identityOptions, ILogger<AccountCleanupJob> logger)
        {
            _userManager = userManager;
            _adminRepository = adminRepository;
            _identityOptions = identityOptions.Value;
            _logger = logger;
        }

        public async Task<int> DeleteExpiredUnconfirmedAccountsAsync()
        {
            // Safety net: without required confirmation, "unconfirmed" means nothing, so delete nobody.
            if (!_identityOptions.SignIn.RequireConfirmedEmail)
            {
                return 0;
            }

            var cutoff = DateTime.UtcNow - MaxAge;
            var expired = await _userManager.Users
                .Where(u => !u.EmailConfirmed && u.CreatedAt < cutoff)
                .OrderBy(u => u.CreatedAt)
                .Take(BatchSize)
                .ToListAsync();

            var deleted = 0;
            foreach (var user in expired)
            {
                // Votes and filed reports don't cascade from the user (see ApplicationDbContext),
                // and one failing delete would stop every later run at this same user.
                await _adminRepository.RemoveVotesByUserAsync(user.Id);
                await _adminRepository.RemoveReportsByUserAsync(user.Id);
                var result = await _userManager.DeleteAsync(user);
                if (result.Succeeded)
                    deleted++;
                else
                    _logger.LogWarning("Couldn't delete unconfirmed account {UserId}: {Errors}", user.Id,
                        string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            if (deleted > 0)
            {
                _logger.LogInformation("Deleted {Count} accounts that were not confirmed within {Hours} hours", deleted, MaxAge.TotalHours);
            }
            return deleted;
        }
    }
}
