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
        private readonly ILogger<SteamLibraryService> _logger;

        public SteamLibraryService(IGameRepository gameRepository, IUserListRepository userListRepository,
            IUserListService userListService, IIGDBImportService importService, ILogger<SteamLibraryService> logger)
        {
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

            return new SteamImportResultDto
            {
                Owned = appIds.Count,
                Matched = matched.Count,
                Added = added,
                ListId = listId,
            };
        }
    }
}
