using SavePoint.Entities.Admin;
using Microsoft.EntityFrameworkCore;
using SavePoint.Common.Dtos.Admin;
using SavePoint.DAL.Contexts;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Users;

namespace SavePoint.DAL.Repositories
{
    public class AdminRepository : IAdminRepository
    {
        private const int MaxPageSize = 100;

        private readonly ApplicationDbContext _context;

        public AdminRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<AdminOverviewDto> GetOverviewAsync(string adminRoleName, int recentImportCount)
        {
            var adminRoleId = await GetRoleIdAsync(adminRoleName);
            var now = DateTimeOffset.UtcNow;

            var recentImports = await _context.ImportJobRuns
                .AsNoTracking()
                .OrderByDescending(j => j.StartedAt)
                .Take(recentImportCount)
                .Select(j => new AdminImportRunDto
                {
                    JobType = j.JobType,
                    Status = j.Status.ToString(),
                    StartedAt = j.StartedAt,
                    CompletedAt = j.CompletedAt,
                    RecordsAdded = j.RecordsAdded,
                    RecordsUpdated = j.RecordsUpdated,
                    RecordsFailed = j.RecordsFailed,
                    ErrorMessage = j.ErrorMessage
                })
                .ToListAsync();

            return new AdminOverviewDto
            {
                UserCount = await _context.Users.CountAsync(),
                AdminCount = adminRoleId == null ? 0 : await _context.UserRoles.CountAsync(ur => ur.RoleId == adminRoleId),
                SuspendedCount = await _context.Users.CountAsync(u => u.LockoutEnd != null && u.LockoutEnd > now),
                GameCount = await _context.Games.CountAsync(),
                ReviewCount = await _context.Reviews.CountAsync(),
                ListCount = await _context.UserLists.CountAsync(l => !l.IsDefault),
                RecentImports = recentImports
            };
        }

        public async Task<AdminUserPageDto> GetUsersAsync(AdminUserQuery query, string adminRoleName)
        {
            var adminRoleId = await GetRoleIdAsync(adminRoleName);
            var now = DateTimeOffset.UtcNow;
            var page = Math.Max(1, query.Page);
            var pageSize = Math.Clamp(query.PageSize, 1, MaxPageSize);

            var users = _context.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                users = users.Where(u =>
                    (u.UserName != null && u.UserName.ToLower().Contains(term)) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    u.DisplayName.ToLower().Contains(term));
            }

            switch (query.Filter?.ToLowerInvariant())
            {
                case "admins":
                    users = users.Where(u => _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId));
                    break;
                case "suspended":
                    users = users.Where(u => u.LockoutEnd != null && u.LockoutEnd > now);
                    break;
            }

            var totalCount = await users.CountAsync();

            var items = await Project(users.OrderBy(u => u.UserName), adminRoleId, now)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return new AdminUserPageDto
            {
                Items = items,
                TotalCount = totalCount,
                PageNumber = page,
                PageSize = pageSize
            };
        }

        public async Task<AdminUserDto?> GetUserAsync(string userId, string adminRoleName)
        {
            var adminRoleId = await GetRoleIdAsync(adminRoleName);
            return await Project(_context.Users.AsNoTracking().Where(u => u.Id == userId), adminRoleId, DateTimeOffset.UtcNow)
                .FirstOrDefaultAsync();
        }

        public async Task RemoveVotesByUserAsync(string userId)
        {
            var votes = await _context.UserListVotes.Where(v => v.UserId == userId).ToListAsync();
            if (votes.Count == 0)
            {
                return;
            }

            var listIds = votes.Select(v => v.UserListId).Distinct().ToList();
            _context.UserListVotes.RemoveRange(votes);
            await _context.SaveChangesAsync();

            // Recalculate the stored totals on the lists this user had voted on.
            var lists = await _context.UserLists.Where(l => listIds.Contains(l.Id)).ToListAsync();
            foreach (var list in lists)
            {
                list.UpvoteCount = await _context.UserListVotes.CountAsync(v => v.UserListId == list.Id && v.IsUpvote);
                list.DownvoteCount = await _context.UserListVotes.CountAsync(v => v.UserListId == list.Id && !v.IsUpvote);
                list.VoteScore = list.UpvoteCount - list.DownvoteCount;
            }

            await _context.SaveChangesAsync();
        }

        public async Task AddAuditEntryAsync(AdminAuditEntry entry)
        {
            _context.AdminAuditEntries.Add(entry);
            await _context.SaveChangesAsync();
        }

        public async Task<AdminAuditPageDto> GetAuditPageAsync(int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

            var query = _context.AdminAuditEntries.AsNoTracking();
            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(a => new AdminAuditEntryDto
                {
                    Id = a.Id,
                    CreatedAt = a.CreatedAt,
                    ActorUserName = a.ActorUserName,
                    Action = a.Action,
                    TargetUserName = a.TargetUserName,
                    Details = a.Details,
                })
                .ToListAsync();

            return new AdminAuditPageDto { Items = items, TotalCount = total, PageNumber = page, PageSize = pageSize };
        }

        private Task<string?> GetRoleIdAsync(string roleName) =>
            _context.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstOrDefaultAsync();

        private IQueryable<AdminUserDto> Project(IQueryable<ApplicationUser> users, string? adminRoleId, DateTimeOffset now) =>
            users.Select(u => new AdminUserDto
            {
                Id = u.Id,
                UserName = u.UserName ?? string.Empty,
                Email = u.Email ?? string.Empty,
                DisplayName = u.DisplayName,
                IsAdmin = _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                IsSuspended = u.LockoutEnd != null && u.LockoutEnd > now,
                EmailConfirmed = u.EmailConfirmed,
                ReviewCount = u.Reviews.Count,
                ListCount = u.UserLists.Count(l => !l.IsDefault)
            });
    }
}
