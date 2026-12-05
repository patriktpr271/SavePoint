using Hangfire;
using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.BusinessLogic.Services
{
    public class SteamLibraryService : ISteamLibraryService
    {
        private readonly IGameRepository _gameRepository;
        private readonly IUserListRepository _userListRepository;
        private readonly IUserListService _userListService;
        private readonly IIGDBImportService _importService;
        private readonly IBackgroundJobClient _jobs;
        private readonly ISteamStoreImportService _steamStore;
        private readonly ILogger<SteamLibraryService> _logger;

        /// <summary>Most app ids one background job looks up (a big library is still a few IGDB calls).</summary>
        public const int MaxMissingPerJob = 2000;

        public SteamLibraryService(IGameRepository gameRepository, IUserListRepository userListRepository,
            IUserListService userListService, IIGDBImportService importService, IBackgroundJobClient jobs,
            ISteamStoreImportService steamStore, ILogger<SteamLibraryService> logger)
        {
            _steamStore = steamStore;
            _jobs = jobs;
            _gameRepository = gameRepository;
            _userListRepository = userListRepository;
            _userListService = userListService;
            _importService = importService;
            _logger = logger;
        }

        public async Task<SteamImportResultDto> ImportOwnedGamesAsync(string userId, IReadOnlyCollection<int> ownedAppIds)
        {
            var appIds = ownedAppIds.Where(id => id > 0).Distinct().ToList();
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

            var listId = await _userListService.GetOrCreateSteamLibraryListIdAsync(userId);
            var added = await _userListRepository.AddGamesToListAsync(listId, matched.Values.ToList(), UserListService.MaxGamesPerList);

            // The rest may be on IGDB but outside the catalogue (the sync only takes mainstream games):
            // import those in the background, they join the list when done.
            var stillMissing = appIds.Where(id => !matched.ContainsKey(id)).Take(MaxMissingPerJob).ToArray();
            if (stillMissing.Length > 0)
                _jobs.Enqueue<ISteamLibraryService>(s => s.ImportMissingGamesAsync(userId, stillMissing));

            return new SteamImportResultDto
            {
                Owned = appIds.Count,
                Matched = matched.Count,
                Added = added,
                LookingUp = stillMissing.Length,
                ListId = listId,
            };
        }

        public async Task ImportMissingGamesAsync(string userId, int[] steamAppIds)
        {
            // The list was made by the import that queued this job; gone means the account is gone.
            var list = await _userListRepository.GetUserDefaultListAsync(userId, UserListService.SteamLibraryListType);
            if (list == null)
                return;

            var imported = await _importService.ImportGamesBySteamAppIdsAsync(steamAppIds);
            var matched = await _gameRepository.GetIdsBySteamAppIdsAsync(steamAppIds);

            // What IGDB doesn't know either: build it from Steam's store page (games only).
            var notOnIgdb = steamAppIds.Where(id => !matched.ContainsKey(id)).ToList();
            var fromSteam = notOnIgdb.Count == 0 ? 0 : await _steamStore.ImportFromSteamStoreAsync(notOnIgdb);
            if (fromSteam > 0)
            {
                foreach (var (appId, gameId) in await _gameRepository.GetIdsBySteamAppIdsAsync(notOnIgdb))
                    matched[appId] = gameId;
            }
            var added = matched.Count == 0 ? 0
                : await _userListRepository.AddGamesToListAsync(list.Id, matched.Values.ToList(), UserListService.MaxGamesPerList);

            _logger.LogInformation(
                "Steam games job for {UserId}: {Requested} app ids, {Imported} from IGDB, {FromSteam} from the Steam store, {Added} added to the list",
                userId, steamAppIds.Length, imported, fromSteam, added);
        }
    }
}
