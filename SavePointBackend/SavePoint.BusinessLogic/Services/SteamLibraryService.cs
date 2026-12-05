using Hangfire;
using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Steam;

namespace SavePoint.BusinessLogic.Services
{
    public class SteamLibraryService : ISteamLibraryService
    {
        private readonly IGameRepository _gameRepository;
        private readonly ISteamLibraryRepository _library;
        private readonly IIGDBImportService _importService;
        private readonly IBackgroundJobClient _jobs;
        private readonly ISteamStoreImportService _steamStore;
        private readonly ISteamStatsClient _stats;
        private readonly ILogger<SteamLibraryService> _logger;

        /// <summary>Most games one achievements refresh asks Steam about.</summary>
        public const int MaxAchievementChecksPerRun = 300;

        /// <summary>Pause between achievement requests, to stay well inside Steam's Web API limits.</summary>
        public static TimeSpan DelayBetweenAchievementChecks { get; set; } = TimeSpan.FromMilliseconds(200);

        /// <summary>Most app ids one background job looks up (a big library is still a few IGDB calls).</summary>
        public const int MaxMissingPerJob = 2000;

        public SteamLibraryService(IGameRepository gameRepository, ISteamLibraryRepository library,
            IIGDBImportService importService, IBackgroundJobClient jobs, ISteamStoreImportService steamStore,
            ISteamStatsClient stats, ILogger<SteamLibraryService> logger)
        {
            _stats = stats;
            _gameRepository = gameRepository;
            _library = library;
            _importService = importService;
            _jobs = jobs;
            _steamStore = steamStore;
            _logger = logger;
        }

        public async Task<List<SteamLibraryEntryDto>> GetLibraryAsync(string userId)
        {
            var rows = await _library.GetForUserAsync(userId);
            return rows.Select(r => new SteamLibraryEntryDto
            {
                Game = r.Game.ToCardDto(),
                SteamAppId = r.SteamAppId,
                PlaytimeMinutes = r.PlaytimeMinutes,
                Playtime2WeeksMinutes = r.Playtime2WeeksMinutes,
                LastPlayedAt = r.LastPlayedAt,
                AchievementsUnlocked = r.AchievementsUnlocked,
                AchievementsTotal = r.AchievementsTotal,
            }).ToList();
        }

        public async Task<SteamImportResultDto> ImportOwnedGamesAsync(string userId, IReadOnlyCollection<SteamOwnedGame> owned)
        {
            var games = owned.Where(g => g.AppId > 0).GroupBy(g => g.AppId).Select(g => g.First()).ToList();
            var appIds = games.Select(g => g.AppId).ToList();
            var matched = await _gameRepository.GetIdsBySteamAppIdsAsync(appIds);

            // Games whose Steam app id isn't stored yet (the backfill hasn't reached them, or they were
            // imported before app ids were): ask IGDB about just these, then look again.
            var unmatched = appIds.Where(id => !matched.ContainsKey(id)).ToList();
            if (unmatched.Count > 0)
            {
                try
                {
                    if (await _importService.LinkSteamAppIdsAsync(unmatched) > 0)
                    {
                        foreach (var (appId, gameId) in await _gameRepository.GetIdsBySteamAppIdsAsync(unmatched))
                            matched[appId] = gameId;
                    }
                }
                catch (Exception ex)
                {
                    // IGDB down or rate limited: import what we can match already.
                    _logger.LogWarning(ex, "Looking up {Count} Steam app ids on IGDB failed", unmatched.Count);
                }
            }

            var added = await _library.SyncAsync(userId, ToEntries(games, matched), removeMissing: true);

            // The rest may be on IGDB outside the catalogue, or only on Steam: fetch those in the background.
            var stillMissing = games.Where(g => !matched.ContainsKey(g.AppId)).Take(MaxMissingPerJob).ToArray();
            if (stillMissing.Length > 0)
                _jobs.Enqueue<ISteamLibraryService>(s => s.ImportMissingGamesAsync(userId, stillMissing));
            _jobs.Enqueue<ISteamLibraryService>(s => s.RefreshAchievementsAsync(userId));

            return new SteamImportResultDto
            {
                Owned = games.Count,
                Matched = matched.Count,
                Added = added,
                LookingUp = stillMissing.Length,
            };
        }

        public async Task ImportMissingGamesAsync(string userId, SteamOwnedGame[] games)
        {
            // Unlinked or deleted since the import queued this: nothing to add to.
            if (!await _library.IsLinkedAsync(userId))
                return;

            var appIds = games.Select(g => g.AppId).ToList();
            var imported = await _importService.ImportGamesBySteamAppIdsAsync(appIds);
            var matched = await _gameRepository.GetIdsBySteamAppIdsAsync(appIds);

            // What IGDB doesn't know either: build it from Steam's store page (games only).
            var notOnIgdb = appIds.Where(id => !matched.ContainsKey(id)).ToList();
            var fromSteam = notOnIgdb.Count == 0 ? 0 : await _steamStore.ImportFromSteamStoreAsync(notOnIgdb);
            if (fromSteam > 0)
            {
                foreach (var (appId, gameId) in await _gameRepository.GetIdsBySteamAppIdsAsync(notOnIgdb))
                    matched[appId] = gameId;
            }

            var added = matched.Count == 0 ? 0
                : await _library.SyncAsync(userId, ToEntries(games, matched), removeMissing: false);

            _logger.LogInformation(
                "Steam games job for {UserId}: {Requested} app ids, {Imported} from IGDB, {FromSteam} from the Steam store, {Added} added to the library",
                userId, games.Length, imported, fromSteam, added);

            if (added > 0)
                _jobs.Enqueue<ISteamLibraryService>(s => s.RefreshAchievementsAsync(userId));
        }

        public async Task RefreshAchievementsAsync(string userId)
        {
            var steamId = await _library.GetSteamIdAsync(userId);
            if (steamId == null)
                return;

            var due = (await _library.GetForUserAsync(userId))
                .Where(e => e.AchievementsCheckedAt == null
                    || e.Playtime2WeeksMinutes > 0
                    || (e.LastPlayedAt.HasValue && e.LastPlayedAt > e.AchievementsCheckedAt))
                .Take(MaxAchievementChecksPerRun)
                .ToList();

            var counts = new Dictionary<int, (int Unlocked, int Total)>();
            for (var i = 0; i < due.Count; i++)
            {
                if (i > 0)
                    await Task.Delay(DelayBetweenAchievementChecks);

                var result = await _stats.GetPlayerAchievementsAsync(steamId, due[i].SteamAppId);
                if (result.Status == SteamAchievementsStatus.Private)
                {
                    _logger.LogInformation("Steam keeps achievements private for {UserId}; stopping the refresh", userId);
                    break;
                }
                if (result.Status == SteamAchievementsStatus.NoAchievements)
                    counts[due[i].SteamAppId] = (0, 0);
                else if (result.Status == SteamAchievementsStatus.Ok)
                    counts[due[i].SteamAppId] = (result.Achievements.Count(a => a.Achieved), result.Achievements.Count);
            }

            await _library.SetAchievementCountsAsync(userId, counts);
            _logger.LogInformation("Achievement refresh for {UserId}: {Checked} of {Due} games read", userId, counts.Count, due.Count);
        }

        public async Task<SteamGameStatsDto?> GetGameStatsAsync(string userId, Guid gameId, CancellationToken ct = default)
        {
            var steamId = await _library.GetSteamIdAsync(userId);
            if (steamId == null)
                return null;

            var entry = await _library.GetEntryAsync(userId, gameId);
            if (entry == null)
                return new SteamGameStatsDto { InLibrary = false };

            var stats = new SteamGameStatsDto
            {
                InLibrary = true,
                SteamAppId = entry.SteamAppId,
                PlaytimeMinutes = entry.PlaytimeMinutes,
                Playtime2WeeksMinutes = entry.Playtime2WeeksMinutes,
                LastPlayedAt = entry.LastPlayedAt,
                AchievementsUnlocked = entry.AchievementsUnlocked,
                AchievementsTotal = entry.AchievementsTotal,
            };

            var player = await _stats.GetPlayerAchievementsAsync(steamId, entry.SteamAppId, ct);
            if (player.Status is SteamAchievementsStatus.Private or SteamAchievementsStatus.Unavailable)
            {
                stats.AchievementsUnavailable = true;
                return stats;
            }
            if (player.Status == SteamAchievementsStatus.NoAchievements)
            {
                stats.AchievementsUnlocked = 0;
                stats.AchievementsTotal = 0;
                await _library.SetAchievementCountsAsync(userId, new Dictionary<int, (int, int)> { [entry.SteamAppId] = (0, 0) });
                return stats;
            }

            var schemaTask = _stats.GetAchievementSchemaAsync(entry.SteamAppId, ct);
            var percentTask = _stats.GetGlobalAchievementPercentagesAsync(entry.SteamAppId, ct);
            await Task.WhenAll(schemaTask, percentTask);
            var schema = schemaTask.Result.ToDictionary(a => a.ApiName);
            var percents = percentTask.Result;

            stats.Achievements = player.Achievements
                .Select(a =>
                {
                    schema.TryGetValue(a.ApiName, out var def);
                    var secret = def?.Hidden == true && !a.Achieved;
                    return new SteamAchievementDto
                    {
                        Name = secret ? "Hidden achievement" : def?.DisplayName ?? a.ApiName,
                        Description = secret ? null : def?.Description,
                        IconUrl = a.Achieved ? def?.IconUrl : def?.IconGrayUrl ?? def?.IconUrl,
                        Unlocked = a.Achieved,
                        UnlockedAt = a.Achieved ? a.UnlockedAt : null,
                        GlobalPercent = percents.TryGetValue(a.ApiName, out var pct) ? Math.Round(pct, 1) : null,
                    };
                })
                .OrderByDescending(a => a.Unlocked)
                .ThenByDescending(a => a.UnlockedAt)
                .ThenByDescending(a => a.GlobalPercent ?? -1)
                .ToList();
            stats.AchievementsUnlocked = player.Achievements.Count(a => a.Achieved);
            stats.AchievementsTotal = player.Achievements.Count;

            // Keep the library's counts in step with what was just read.
            await _library.SetAchievementCountsAsync(userId, new Dictionary<int, (int, int)>
            {
                [entry.SteamAppId] = (stats.AchievementsUnlocked.Value, stats.AchievementsTotal.Value),
            });
            return stats;
        }

        public Task ClearLibraryAsync(string userId) => _library.DeleteForUserAsync(userId);

        private static List<SteamLibraryGame> ToEntries(IEnumerable<SteamOwnedGame> games, IReadOnlyDictionary<int, Guid> matched) =>
            games
                .Where(g => matched.ContainsKey(g.AppId))
                .Select(g => new SteamLibraryGame
                {
                    GameId = matched[g.AppId],
                    SteamAppId = g.AppId,
                    PlaytimeMinutes = g.PlaytimeMinutes,
                    Playtime2WeeksMinutes = g.Playtime2WeeksMinutes,
                    LastPlayedAt = g.LastPlayedAt,
                })
                .ToList();
    }
}
