using Microsoft.EntityFrameworkCore;
using SavePoint.DAL.Contexts;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Steam;

namespace SavePoint.DAL.Repositories
{
    public class SteamLibraryRepository : ISteamLibraryRepository
    {
        private readonly ApplicationDbContext _context;

        public SteamLibraryRepository(ApplicationDbContext context) => _context = context;

        public async Task<List<SteamLibraryGame>> GetForUserAsync(string userId)
        {
            return await _context.SteamLibraryGames
                .AsNoTracking()
                .Include(s => s.Game)
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.LastPlayedAt.HasValue)
                .ThenByDescending(s => s.LastPlayedAt)
                .ThenByDescending(s => s.PlaytimeMinutes)
                .ThenBy(s => s.Game.Name)
                .ToListAsync();
        }

        public async Task<int> SyncAsync(string userId, IReadOnlyCollection<SteamLibraryGame> entries, bool removeMissing)
        {
            var existing = await _context.SteamLibraryGames.Where(s => s.UserId == userId).ToListAsync();
            var byGame = existing.ToDictionary(s => s.GameId);
            var now = DateTime.UtcNow;
            var added = 0;
            var seen = new HashSet<Guid>();

            foreach (var entry in entries)
            {
                // Two owned app ids can map to one game (editions): keep the most played one.
                if (!seen.Add(entry.GameId))
                {
                    var kept = byGame[entry.GameId];
                    if (entry.PlaytimeMinutes > kept.PlaytimeMinutes)
                    {
                        kept.SteamAppId = entry.SteamAppId;
                        kept.PlaytimeMinutes = entry.PlaytimeMinutes;
                        kept.Playtime2WeeksMinutes = entry.Playtime2WeeksMinutes;
                        kept.LastPlayedAt = entry.LastPlayedAt;
                    }
                    continue;
                }

                if (byGame.TryGetValue(entry.GameId, out var row))
                {
                    row.SteamAppId = entry.SteamAppId;
                    row.PlaytimeMinutes = entry.PlaytimeMinutes;
                    row.Playtime2WeeksMinutes = entry.Playtime2WeeksMinutes;
                    row.LastPlayedAt = entry.LastPlayedAt;
                    row.UpdatedAt = now;
                }
                else
                {
                    row = new SteamLibraryGame
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        GameId = entry.GameId,
                        SteamAppId = entry.SteamAppId,
                        PlaytimeMinutes = entry.PlaytimeMinutes,
                        Playtime2WeeksMinutes = entry.Playtime2WeeksMinutes,
                        LastPlayedAt = entry.LastPlayedAt,
                        CreatedAt = now,
                        UpdatedAt = now,
                    };
                    _context.SteamLibraryGames.Add(row);
                    byGame[entry.GameId] = row;
                    added++;
                }
            }

            if (removeMissing)
                _context.SteamLibraryGames.RemoveRange(existing.Where(s => !seen.Contains(s.GameId)));

            await _context.SaveChangesAsync();
            return added;
        }

        public async Task<SteamLibraryGame?> GetEntryAsync(string userId, Guid gameId)
        {
            return await _context.SteamLibraryGames.AsNoTracking()
                .FirstOrDefaultAsync(s => s.UserId == userId && s.GameId == gameId);
        }

        public async Task SetAchievementCountsAsync(string userId, IReadOnlyDictionary<int, (int Unlocked, int Total)> countsByAppId)
        {
            if (countsByAppId.Count == 0)
                return;
            var appIds = countsByAppId.Keys.ToList();
            var rows = await _context.SteamLibraryGames
                .Where(s => s.UserId == userId && appIds.Contains(s.SteamAppId))
                .ToListAsync();
            var now = DateTime.UtcNow;
            foreach (var row in rows)
            {
                var (unlocked, total) = countsByAppId[row.SteamAppId];
                row.AchievementsUnlocked = unlocked;
                row.AchievementsTotal = total;
                row.AchievementsCheckedAt = now;
            }
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }

        public async Task DeleteForUserAsync(string userId)
        {
            await _context.SteamLibraryGames.Where(s => s.UserId == userId).ExecuteDeleteAsync();
        }

        public async Task<string?> GetSteamIdAsync(string userId)
        {
            return await _context.Users.Where(u => u.Id == userId).Select(u => u.SteamId).FirstOrDefaultAsync();
        }

        public async Task<bool> IsLinkedAsync(string userId)
        {
            return await _context.Users.AnyAsync(u => u.Id == userId && u.SteamId != null);
        }
    }
}
