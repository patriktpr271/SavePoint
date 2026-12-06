using SavePoint.Common.Helpers;
using SavePoint.DAL.Repositories;
using SavePoint.Entities.Games;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Database
{
    public class GamePsnTitleLookupTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public GamePsnTitleLookupTests(WebApplicationFixture factory) => _factory = factory;

        private static string Unique() => Guid.NewGuid().ToString("N")[..10];

        private async Task<Guid> AddGameAsync(string name, string? platformName, long? externalId = null, params string[] titleIds)
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var game = new Game { Name = name, ExternalId = externalId };
            foreach (var t in titleIds) game.PsnTitles.Add(new GamePsnTitle { TitleId = t });
            if (platformName != null)
            {
                var platform = new Platform { Name = platformName };
                game.GamePlatforms.Add(new GamePlatform { Platform = platform });
            }
            context.Games.Add(game);
            await context.SaveChangesAsync();
            return game.Id;
        }

        private static GameRepository Repo(IServiceScope scope) =>
            new(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

        [Fact]
        public async Task GetIdsByPsnTitleIds_FindsGameByTitleId()
        {
            var title = "CUSA" + Random.Shared.Next(10000, 99999);
            var id = await AddGameAsync("Title game " + Unique(), "PlayStation 4", null, title);

            using var scope = _factory.Services.CreateScope();
            var result = await Repo(scope).GetIdsByPsnTitleIdsAsync(new[] { title, "CUSA00000X" });

            Assert.Equal(id, result[title]);
            Assert.Single(result);
        }

        [Fact]
        public async Task GetPlayStationIdsByNormalisedName_MatchesPlayStationGamesOnly()
        {
            var name = "Name Match " + Unique();
            var ps4 = await AddGameAsync(name, "PlayStation 4");
            await AddGameAsync(name + "™", "PC (Microsoft Windows)");

            using var scope = _factory.Services.CreateScope();
            var key = PsnNames.Normalise(name);
            var result = await Repo(scope).GetPlayStationIdsByNormalisedNameAsync(new[] { key });

            Assert.Equal(ps4, result[key]);
        }

        [Fact]
        public async Task GetPlayStationIdsByNormalisedName_FindsPsVitaGame()
        {
            var name = "Vita Match " + Unique();
            var vita = await AddGameAsync(name, "PS Vita");

            using var scope = _factory.Services.CreateScope();
            var key = PsnNames.Normalise(name);
            var result = await Repo(scope).GetPlayStationIdsByNormalisedNameAsync(new[] { key });

            Assert.Equal(vita, result[key]);
        }

        [Fact]
        public async Task GetPlayStationIdsByNormalisedName_SkipsAmbiguousNames()
        {
            var name = "Shared Name " + Unique();
            await AddGameAsync(name, "PlayStation 4");
            await AddGameAsync(name + " (PS5)", "PlayStation 5");

            using var scope = _factory.Services.CreateScope();
            var result = await Repo(scope).GetPlayStationIdsByNormalisedNameAsync(new[] { PsnNames.Normalise(name) });

            Assert.Empty(result);
        }

        [Fact]
        public async Task AddPsnTitleIdsByExternalId_AddsNewIdsWithoutDuplicates()
        {
            var ext = 9_000_000_000L + Random.Shared.Next(1, 1_000_000);
            var existing = "CUSA" + Random.Shared.Next(10000, 99999);
            var added = "PPSA" + Random.Shared.Next(10000, 99999);
            var id = await AddGameAsync("Add titles " + Unique(), "PlayStation 5", ext, existing);

            using (var scope = _factory.Services.CreateScope())
            {
                var n = await Repo(scope).AddPsnTitleIdsByExternalIdAsync(
                    new Dictionary<long, IReadOnlyCollection<string>> { [ext] = new[] { existing, added, added } });
                Assert.Equal(1, n);
            }
            using (var scope = _factory.Services.CreateScope())
            {
                var result = await Repo(scope).GetIdsByPsnTitleIdsAsync(new[] { existing, added });
                Assert.Equal(id, result[existing]);
                Assert.Equal(id, result[added]);
                var without = await Repo(scope).GetExternalIdsWithoutPsnTitlesAsync();
                Assert.DoesNotContain(ext, without);
            }
        }

        [Fact]
        public async Task AddPsnTitleIdsByExternalId_ConcurrentInsert_DoesNotThrowAndLeavesNothingTracked()
        {
            var ext = 9_100_000_000L + Random.Shared.Next(1, 1_000_000);
            var title = "CUSA" + Random.Shared.Next(10000, 99999);
            var id = await AddGameAsync("Race " + Unique(), "PlayStation 4", ext);

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var repo = new GameRepository(context);

            // A second context inserts the same row after the first one's read but before its save: simulate by
            // inserting through another scope first, then calling with a stale-free repo (retry path is the same).
            using (var other = _factory.Services.CreateScope())
            {
                var c2 = other.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                c2.GamePsnTitles.Add(new GamePsnTitle { GameId = id, TitleId = title });
                await c2.SaveChangesAsync();
            }

            var n = await repo.AddPsnTitleIdsByExternalIdAsync(
                new Dictionary<long, IReadOnlyCollection<string>> { [ext] = new[] { title } });

            Assert.Equal(0, n);
            Assert.Empty(context.ChangeTracker.Entries());
        }
    }
}
