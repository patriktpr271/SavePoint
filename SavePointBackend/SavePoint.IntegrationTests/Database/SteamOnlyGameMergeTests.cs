using SavePoint.IntegrationTests.Fixtures;
using SavePoint.DAL.Repositories;
using SavePoint.Entities.Games;

namespace SavePoint.IntegrationTests.Database
{
    /// <summary>A game first created from Steam's store data and later imported from IGDB stays one game.</summary>
    public class SteamOnlyGameMergeTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public SteamOnlyGameMergeTests(WebApplicationFixture factory) => _factory = factory;

        private static Game SteamOnly(int appId) => new()
        {
            Id = Guid.NewGuid(), ExternalId = null, SteamAppId = appId, Name = "From Steam",
            CoverUrl = "https://shared.akamai.steamstatic.com/x.jpg", ReleaseDate = DateTime.UtcNow,
        };

        private static Game FromIgdb(long externalId, int appId) => new()
        {
            Id = Guid.NewGuid(), ExternalId = externalId, SteamAppId = appId, Name = "From IGDB",
            Rating = 8.1, ReleaseDate = DateTime.UtcNow,
        };

        [Fact]
        public async Task AddRange_IgdbGameWithSteamOnlyTwin_FillsInTheExistingRow()
        {
            var appId = Random.Shared.Next(5_000_000, 9_000_000);
            var externalId = Random.Shared.NextInt64(900_000_000, 999_999_999);
            var steamOnly = SteamOnly(appId);

            using (var scope = _factory.Services.CreateScope())
            {
                var repo = new GameRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                await repo.AddRangeAsync(new[] { steamOnly });
                await repo.AddRangeAsync(new[] { FromIgdb(externalId, appId) });
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rows = await context.Games.AsNoTracking().Where(g => g.SteamAppId == appId).ToListAsync();
                rows.Should().ContainSingle();
                rows[0].Id.Should().Be(steamOnly.Id);
                rows[0].ExternalId.Should().Be(externalId);
                rows[0].Name.Should().Be("From IGDB");
                rows[0].Rating.Should().Be(8.1);
            }
        }

        [Fact]
        public async Task InsertOrUpdate_IgdbGameWithSteamOnlyTwin_FillsInTheExistingRow()
        {
            var appId = Random.Shared.Next(5_000_000, 9_000_000);
            var externalId = Random.Shared.NextInt64(900_000_000, 999_999_999);
            var steamOnly = SteamOnly(appId);

            using (var scope = _factory.Services.CreateScope())
            {
                var repo = new GameRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                await repo.AddRangeAsync(new[] { steamOnly });
                await repo.InsertOrUpdateAsync(FromIgdb(externalId, appId));
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rows = await context.Games.AsNoTracking().Where(g => g.SteamAppId == appId).ToListAsync();
                rows.Should().ContainSingle().Which.ExternalId.Should().Be(externalId);
            }
        }
    }
}
