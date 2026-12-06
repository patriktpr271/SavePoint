using Microsoft.EntityFrameworkCore;
using SavePoint.DAL.Contexts;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Psn;

namespace SavePoint.DAL.Repositories
{
    public class PsnLibraryRepository : IPsnLibraryRepository
    {
        private readonly ApplicationDbContext _context;

        public PsnLibraryRepository(ApplicationDbContext context) => _context = context;

        public async Task<int> SetGameIdsAsync(string userId, IReadOnlyDictionary<Guid, Guid> gameIdByRowId)
        {
            var updated = 0;
            foreach (var (rowId, gameId) in gameIdByRowId)
            {
                // Only rows still unmatched: a newer import may have replaced or matched them meanwhile.
                updated += await _context.PsnLibraryGames
                    .Where(p => p.Id == rowId && p.UserId == userId && p.GameId == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.GameId, gameId));
            }
            return updated;
        }

        public async Task<List<PsnLibraryGame>> GetForUserAsync(string userId)
        {
            return await _context.PsnLibraryGames
                .AsNoTracking()
                .Include(p => p.Game)
                .Include(p => p.Titles)
                .Where(p => p.UserId == userId)
                .ToListAsync();
        }

        public async Task<bool> ReplaceForUserAsync(string userId, string accountId, IReadOnlyCollection<PsnLibraryGame> rows)
        {
            // Postgres runs with a retrying execution strategy, which only allows a hand-started
            // transaction inside strategy.ExecuteAsync; each retry replays the whole unit from a clean tracker.
            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
            _context.ChangeTracker.Clear();
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var now = DateTime.UtcNow;

            // Unlinked or relinked to another account since the import read from Sony: write nothing.
            // An UPDATE (not a read) so the user row stays locked until commit: Set/ClearLink wait for this import.
            var stillLinked = await _context.Users.Where(u => u.Id == userId && u.PsnAccountId == accountId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.PsnLastImportAt, now));
            if (stillLinked != 1)
                return false;

            var existing = await _context.PsnLibraryGames
                .Include(p => p.Titles)
                .Where(p => p.UserId == userId)
                .ToListAsync();

            var byNp = existing.Where(e => e.NpCommunicationId != null)
                .ToDictionary(e => e.NpCommunicationId!);
            var byTitle = new Dictionary<string, PsnLibraryGame>();
            foreach (var row in existing)
                foreach (var title in row.Titles)
                    byTitle.TryAdd(title.TitleId, row);

            var kept = new HashSet<Guid>();
            var seenTitles = new HashSet<string>();
            var newTitles = new List<(PsnLibraryGame Row, PsnLibraryTitle Title)>();

            foreach (var incoming in rows)
            {
                PsnLibraryGame? target = null;
                if (incoming.NpCommunicationId != null)
                    byNp.TryGetValue(incoming.NpCommunicationId, out target);
                if (target == null)
                    target = incoming.Titles.Select(t => byTitle.GetValueOrDefault(t.TitleId)).FirstOrDefault(e => e != null);

                // The same existing row can only be claimed once per import; a second claimant becomes a new row.
                if (target != null && !kept.Add(target.Id))
                    target = null;

                if (target == null)
                {
                    target = new PsnLibraryGame { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
                    _context.PsnLibraryGames.Add(target);
                    kept.Add(target.Id);
                }
                else
                {
                    target.UpdatedAt = now;
                }

                target.GameId = incoming.GameId;
                target.NpCommunicationId = incoming.NpCommunicationId;
                target.Name = incoming.Name;
                target.IconUrl = incoming.IconUrl;
                target.Platform = incoming.Platform;
                target.NpServiceName = incoming.NpServiceName;
                target.TrophyProgress = incoming.TrophyProgress;
                target.EarnedPlatinum = incoming.EarnedPlatinum;
                target.EarnedGold = incoming.EarnedGold;
                target.EarnedSilver = incoming.EarnedSilver;
                target.EarnedBronze = incoming.EarnedBronze;
                target.DefinedPlatinum = incoming.DefinedPlatinum;
                target.DefinedGold = incoming.DefinedGold;
                target.DefinedSilver = incoming.DefinedSilver;
                target.DefinedBronze = incoming.DefinedBronze;
                target.TrophiesUpdatedAt = incoming.TrophiesUpdatedAt;

                foreach (var title in incoming.Titles)
                {
                    // A title id belongs to one row per user (first one wins).
                    if (!seenTitles.Add(title.TitleId))
                        continue;
                    newTitles.Add((target, new PsnLibraryTitle
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        TitleId = title.TitleId,
                        PlaytimeMinutes = title.PlaytimeMinutes,
                        LastPlayedAt = title.LastPlayedAt,
                        CreatedAt = now,
                        UpdatedAt = now,
                    }));
                }
            }

            _context.PsnLibraryGames.RemoveRange(existing.Where(e => !kept.Contains(e.Id)));
            // Titles are rebuilt from scratch so a title id moving between rows cannot trip the unique index.
            _context.PsnLibraryTitles.RemoveRange(existing.Where(e => kept.Contains(e.Id)).SelectMany(e => e.Titles));
            await _context.SaveChangesAsync();

            foreach (var (row, title) in newTitles)
            {
                title.PsnLibraryGameId = row.Id;
                _context.PsnLibraryTitles.Add(title);
            }
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            _context.ChangeTracker.Clear();
            return true;
            });
        }

        public async Task DeleteForUserAsync(string userId)
        {
            await _context.PsnLibraryTitles.Where(t => t.UserId == userId).ExecuteDeleteAsync();
            await _context.PsnLibraryGames.Where(p => p.UserId == userId).ExecuteDeleteAsync();
        }

        public async Task<List<PsnLibraryGame>> GetRowsForGameAsync(string userId, Guid gameId)
        {
            return await _context.PsnLibraryGames
                .AsNoTracking()
                .Include(p => p.Titles)
                .Where(p => p.UserId == userId && p.GameId == gameId)
                .ToListAsync();
        }

        public async Task<(string? AccountId, DateTime? LastImportAt)> GetLinkAsync(string userId)
        {
            var link = await _context.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.PsnAccountId, u.PsnLastImportAt })
                .FirstOrDefaultAsync();
            return (link?.PsnAccountId, link?.PsnLastImportAt);
        }

        public async Task<PsnUserLink?> GetStatusAsync(string userId)
        {
            return await _context.Users.AsNoTracking()
                .Where(u => u.Id == userId && u.PsnAccountId != null)
                .Select(u => new PsnUserLink(u.PsnAccountId!, u.PsnOnlineId, u.PsnAvatarUrl, u.PsnLastImportAt,
                    u.PsnTrophiesVisible, u.PsnHistoryVisible, u.PsnTrophySummaryJson))
                .FirstOrDefaultAsync();
        }

        public async Task SetLinkAsync(string userId, PsnUserLink link)
        {
            await _context.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.PsnAccountId, link.AccountId)
                .SetProperty(u => u.PsnOnlineId, link.OnlineId)
                .SetProperty(u => u.PsnAvatarUrl, link.AvatarUrl)
                .SetProperty(u => u.PsnLastImportAt, (DateTime?)null)
                .SetProperty(u => u.PsnTrophiesVisible, link.TrophiesVisible)
                .SetProperty(u => u.PsnHistoryVisible, link.HistoryVisible)
                .SetProperty(u => u.PsnTrophySummaryJson, link.TrophySummaryJson));
        }

        public async Task ClearLinkAsync(string userId)
        {
            await _context.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.PsnAccountId, (string?)null)
                .SetProperty(u => u.PsnOnlineId, (string?)null)
                .SetProperty(u => u.PsnAvatarUrl, (string?)null)
                .SetProperty(u => u.PsnLastImportAt, (DateTime?)null)
                .SetProperty(u => u.PsnTrophiesVisible, false)
                .SetProperty(u => u.PsnHistoryVisible, false)
                .SetProperty(u => u.PsnTrophySummaryJson, (string?)null));
        }

        public async Task<bool> SetImportResultAsync(string userId, string accountId, DateTime importedAt,
            bool trophiesVisible, bool historyVisible, string? trophySummaryJson)
        {
            var updated = await _context.Users.Where(u => u.Id == userId && u.PsnAccountId == accountId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.PsnLastImportAt, importedAt)
                    .SetProperty(u => u.PsnTrophiesVisible, trophiesVisible)
                    .SetProperty(u => u.PsnHistoryVisible, historyVisible)
                    .SetProperty(u => u.PsnTrophySummaryJson, trophySummaryJson));
            return updated > 0;
        }
    }
}
