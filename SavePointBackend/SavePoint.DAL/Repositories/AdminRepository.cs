using SavePoint.Entities.Admin;
using SavePoint.Entities.Lists;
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
                OpenReportCount = await CountListsWithOpenReportsAsync(),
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

        public async Task<AdminListPageDto> GetReportedListsAsync(int page, int pageSize)
        {
            var lists = _context.UserLists.AsNoTracking().Where(l => l.Reports.Any(r => r.ResolvedAt == null));
            var ordered = ProjectLists(lists)
                .OrderByDescending(l => l.OpenReportCount)
                .ThenByDescending(l => l.LatestReportAt);
            return await PageListsAsync(lists, ordered, page, pageSize);
        }

        public async Task<AdminListPageDto> GetFlaggedListsAsync(int page, int pageSize)
        {
            var lists = _context.UserLists.AsNoTracking().Where(l => l.ModerationFlag != null);
            var ordered = ProjectLists(lists.OrderByDescending(l => l.ModerationCheckedAt).ThenBy(l => l.Id));
            return await PageListsAsync(lists, ordered, page, pageSize);
        }

        public async Task<bool> ClearModerationFlagAsync(Guid listId) =>
            await _context.UserLists
                .Where(l => l.Id == listId && l.ModerationFlag != null)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.ModerationFlag, (string?)null)) > 0;

        public async Task<AdminListPageDto> GetListsAsync(AdminListQuery query)
        {
            var lists = _context.UserLists.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                lists = lists.Where(l =>
                    l.Name.ToLower().Contains(term) ||
                    l.Description.ToLower().Contains(term) ||
                    (l.User.UserName != null && l.User.UserName.ToLower().Contains(term)));
            }

            switch (query.Visibility?.ToLowerInvariant())
            {
                case "public":
                    lists = lists.Where(l => l.IsPublic);
                    break;
                case "private":
                    lists = lists.Where(l => !l.IsPublic);
                    break;
            }

            var ordered = ProjectLists(lists.OrderByDescending(l => l.CreatedAt).ThenBy(l => l.Id));
            return await PageListsAsync(lists, ordered, query.Page, query.PageSize);
        }

        public Task<int> CountListsWithOpenReportsAsync() =>
            _context.UserLists.CountAsync(l => l.Reports.Any(r => r.ResolvedAt == null));

        public Task<List<AdminListReportDto>> GetOpenReportsAsync(Guid listId) =>
            _context.ListReports.AsNoTracking()
                .Where(r => r.UserListId == listId && r.ResolvedAt == null)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new AdminListReportDto
                {
                    Id = r.Id,
                    Reason = r.Reason,
                    Note = r.Note,
                    ReporterUserName = r.Reporter.UserName ?? string.Empty,
                    CreatedAt = r.CreatedAt,
                })
                .ToListAsync();

        public Task<UserList?> GetListWithOwnerAsync(Guid listId) =>
            _context.UserLists.Include(l => l.User).FirstOrDefaultAsync(l => l.Id == listId);

        public Task DeleteListAsync(Guid listId) =>
            _context.UserLists.Where(l => l.Id == listId).ExecuteDeleteAsync();

        public Task<int> ResolveOpenReportsAsync(Guid listId)
        {
            var now = DateTime.UtcNow;
            return _context.ListReports
                .Where(r => r.UserListId == listId && r.ResolvedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.ResolvedAt, now));
        }

        public Task RemoveReportsByUserAsync(string userId) =>
            _context.ListReports.Where(r => r.ReporterUserId == userId).ExecuteDeleteAsync();

        private sealed class ListRow
        {
            public AdminListDto Dto { get; set; } = null!;
            public int OpenReportCount { get; set; }
            public DateTime? LatestReportAt { get; set; }
        }

        private static IQueryable<ListRow> ProjectLists(IQueryable<UserList> lists) =>
            lists.Select(l => new ListRow
            {
                OpenReportCount = l.Reports.Count(r => r.ResolvedAt == null),
                LatestReportAt = l.Reports.Where(r => r.ResolvedAt == null).Max(r => (DateTime?)r.CreatedAt),
                Dto = new AdminListDto
                {
                    Id = l.Id,
                    Name = l.Name,
                    Description = l.Description,
                    OwnerId = l.UserId,
                    OwnerUserName = l.User.UserName ?? string.Empty,
                    IsPublic = l.IsPublic,
                    IsDefault = l.IsDefault,
                    GameCount = l.UserListItems.Count,
                    ModerationFlag = l.ModerationFlag,
                },
            });

        private async Task<AdminListPageDto> PageListsAsync(IQueryable<UserList> filtered, IQueryable<ListRow> ordered, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

            var total = await filtered.CountAsync();
            var rows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

            var ids = rows.Select(r => r.Dto.Id).ToList();
            var reasons = await _context.ListReports.AsNoTracking()
                .Where(r => ids.Contains(r.UserListId) && r.ResolvedAt == null)
                .GroupBy(r => new { r.UserListId, r.Reason })
                .Select(g => new { g.Key.UserListId, g.Key.Reason, Count = g.Count() })
                .ToListAsync();

            foreach (var row in rows)
            {
                row.Dto.OpenReportCount = row.OpenReportCount;
                row.Dto.LatestReportAt = row.LatestReportAt;
                row.Dto.OpenReportsByReason = reasons.Where(r => r.UserListId == row.Dto.Id).ToDictionary(r => r.Reason, r => r.Count);
            }

            return new AdminListPageDto { Items = rows.Select(r => r.Dto).ToList(), TotalCount = total, PageNumber = page, PageSize = pageSize };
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
