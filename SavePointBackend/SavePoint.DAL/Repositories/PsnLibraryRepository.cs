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

        public async Task<List<PsnLibraryGame>> GetForUserAsync(string userId)
        {
            return await _context.PsnLibraryGames
                .AsNoTracking()
                .Include(p => p.Game)
                .Include(p => p.Titles)
                .Where(p => p.UserId == userId)
                .ToListAsync();
        }

        public async Task ReplaceForUserAsync(string userId, IReadOnlyCollection<PsnLibraryGame> rows)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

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

            var now = DateTime.UtcNow;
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

                // The same existing row can only be claimed once per import.
                if (target != null && !kept.Add(target.Id))
                    continue;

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
    }
}
