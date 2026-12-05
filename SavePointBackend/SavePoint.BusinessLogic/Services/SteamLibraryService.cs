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
        private readonly ILogger<SteamLibraryService> _logger;

        /// <summary>Most app ids one background job looks up (a big library is still a few IGDB calls).</summary>
        public const int MaxMissingPerJob = 2000;

        public SteamLibraryService(IGameRepository gameRepository, ISteamLibraryRepository library,
            IIGDBImportService importService, IBackgroundJobClient jobs, ISteamStoreImportService steamStore,
            ILogger<SteamLibraryService> logger)
        {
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
                LastPlayedAt = r.LastPlayedAt,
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
                    LastPlayedAt = g.LastPlayedAt,
                })
                .ToList();
    }
}
