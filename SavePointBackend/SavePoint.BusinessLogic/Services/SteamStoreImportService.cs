using Microsoft.Extensions.Logging;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.Common.Enums;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Games;

namespace SavePoint.BusinessLogic.Services
{
    /// <summary>
    /// Games that only Steam knows: built from store.steampowered.com data and stored without an IGDB id.
    /// If IGDB adds the game later, the IGDB import fills in this same row (matched by Steam app id).
    /// </summary>
    public class SteamStoreImportService : ISteamStoreImportService
    {
        /// <summary>Steam allows about 200 store requests per 5 minutes: one every 1.5 s stays under it.</summary>
        public static TimeSpan DelayBetweenRequests { get; set; } = TimeSpan.FromMilliseconds(1600);

        /// <summary>Most apps one call asks Steam about, so one big library can't hog the rate limit.</summary>
        public const int MaxAppsPerRun = 100;

        /// <summary>Steam genre name -> IGDB genre name (SavePoint's genres come from IGDB). Others have no match.</summary>
        private static readonly Dictionary<string, string> GenreNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Adventure"] = "Adventure",
            ["Indie"] = "Indie",
            ["Racing"] = "Racing",
            ["RPG"] = "Role-playing (RPG)",
            ["Simulation"] = "Simulator",
            ["Sports"] = "Sport",
            ["Strategy"] = "Strategy",
        };

        private readonly ISteamStoreClient _store;
        private readonly IGameRepository _games;
        private readonly IGenreRepository _genres;
        private readonly IPlatfromRepository _platforms;
        private readonly ICompanyRepository _companies;
        private readonly ILogger<SteamStoreImportService> _logger;

        public SteamStoreImportService(ISteamStoreClient store, IGameRepository games, IGenreRepository genres,
            IPlatfromRepository platforms, ICompanyRepository companies, ILogger<SteamStoreImportService> logger)
        {
            _store = store;
            _games = games;
            _genres = genres;
            _platforms = platforms;
            _companies = companies;
            _logger = logger;
        }

        public async Task<int> ImportFromSteamStoreAsync(IReadOnlyCollection<int> steamAppIds, CancellationToken ct = default)
        {
            // Skip ones another run created meanwhile.
            var known = await _games.GetIdsBySteamAppIdsAsync(steamAppIds);
            var todo = steamAppIds.Distinct().Where(id => !known.ContainsKey(id)).Take(MaxAppsPerRun).ToList();
            if (todo.Count == 0)
                return 0;

            var details = new List<SteamAppDetails>();
            for (var i = 0; i < todo.Count; i++)
            {
                if (i > 0)
                    await Task.Delay(DelayBetweenRequests, ct);
                try
                {
                    var app = await _store.GetAppDetailsAsync(todo[i], ct);
                    if (app != null && app.Type == "game" && !string.IsNullOrWhiteSpace(app.Name))
                        details.Add(app);
                }
                catch (SteamRateLimitedException)
                {
                    _logger.LogWarning("Steam store rate limit hit after {Count} apps; the rest wait for the next import", i);
                    break;
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "Steam store lookup for app {AppId} failed", todo[i]);
                }
            }

            if (details.Count == 0)
                return 0;

            var genresByName = (await _genres.GetAllAsync())
                .GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
            var platformsByName = (await _platforms.GetAllAsync())
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
            var companyNames = details.SelectMany(d => d.Developers.Concat(d.Publishers));
            var companiesByName = (await _companies.GetByNamesAsync(companyNames))
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
            _games.ClearTracking();

            var games = details.Select(d => ToGame(d, genresByName, platformsByName, companiesByName)).ToList();
            await _games.AddRangeAsync(games);
            _logger.LogInformation("Created {Count} games from Steam store data", games.Count);
            return games.Count;
        }

        public async Task<int> BackfillAdultFlagsAsync(CancellationToken ct = default)
        {
            var appIds = await _games.GetSteamOnlyAppIdsAsync();
            var adult = new List<int>();
            for (var i = 0; i < appIds.Count; i++)
            {
                if (i > 0)
                    await Task.Delay(DelayBetweenRequests, ct);
                try
                {
                    var app = await _store.GetAppDetailsAsync(appIds[i], ct);
                    if (app != null && AdultContentRules.IsAdult(app.ContentDescriptorIds))
                        adult.Add(appIds[i]);
                }
                catch (SteamRateLimitedException)
                {
                    _logger.LogWarning("Steam store rate limit hit after {Count} of {Total} apps in the adult flag backfill", i, appIds.Count);
                    break;
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "Steam store lookup for app {AppId} failed", appIds[i]);
                }
            }

            var updated = await _games.SetAdultBySteamAppIdsAsync(adult);
            _logger.LogInformation("Adult flag backfill: {Adult} of {Total} Steam-only games are adult, {Updated} newly flagged",
                adult.Count, appIds.Count, updated);
            return updated;
        }

        public static Game ToGame(SteamAppDetails app, IReadOnlyDictionary<string, Guid> genresByName,
            IReadOnlyDictionary<string, Guid> platformsByName, IReadOnlyDictionary<string, Guid> companiesByName)
        {
            var now = DateTime.UtcNow;
            var game = new Game
            {
                Id = Guid.NewGuid(),
                ExternalId = null,
                SteamAppId = app.AppId,
                Name = app.Name,
                Summary = app.ShortDescription,
                CoverUrl = app.CoverUrl,
                Rating = 0,
                ReleaseDate = app.ReleaseDate ?? DateTime.MinValue,
                IsAdult = AdultContentRules.IsAdult(app.ContentDescriptorIds),
                CreatedAt = now,
                UpdatedAt = now,
            };

            foreach (var genreId in app.Genres
                .Select(g => GenreNames.TryGetValue(g, out var igdbName) && genresByName.TryGetValue(igdbName, out var id) ? id : (Guid?)null)
                .OfType<Guid>().Distinct())
            {
                game.GameGenres.Add(new GameGenre { Id = Guid.NewGuid(), GameId = game.Id, GenreId = genreId });
            }

            var platformNames = new List<string>();
            if (app.Windows) platformNames.Add("PC (Microsoft Windows)");
            if (app.Mac) platformNames.Add("Mac");
            if (app.Linux) platformNames.Add("Linux");
            foreach (var name in platformNames)
            {
                if (platformsByName.TryGetValue(name, out var platformId))
                    game.GamePlatforms.Add(new GamePlatform { Id = Guid.NewGuid(), GameId = game.Id, PlatformId = platformId });
            }

            void AddCompanies(IEnumerable<string> names, CompanyRole role)
            {
                foreach (var companyId in names.Select(n => companiesByName.TryGetValue(n, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct())
                    game.GameCompanies.Add(new GameCompany { Id = Guid.NewGuid(), GameId = game.Id, CompanyId = companyId, Role = role });
            }
            AddCompanies(app.Developers, CompanyRole.Developer);
            AddCompanies(app.Publishers, CompanyRole.Publisher);

            return game;
        }
    }
}
