using SavePoint.DAL.Repositories;
using SavePoint.Entities.Games;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Database
{
    /// <summary>Adult games (Game.IsAdult) are left out of listings unless asked for, and the flag is only ever set.</summary>
    public class AdultGameRepositoryTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public AdultGameRepositoryTests(WebApplicationFixture factory) => _factory = factory;

        private static Game NewGame(string name, bool adult, long? externalId = null, int? steamAppId = null) => new()
        {
            Id = Guid.NewGuid(), Name = name, IsAdult = adult, ExternalId = externalId, SteamAppId = steamAppId,
            ReleaseDate = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };

        private async Task<T> WithRepo<T>(Func<GameRepository, ApplicationDbContext, Task<T>> run)
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await run(new GameRepository(context), context);
        }

        [Fact]
        public async Task GetGames_LeavesOutAdultGames_UnlessIncluded()
        {
            var tag = "Adultrepo" + Guid.NewGuid().ToString("N")[..8];
            await WithRepo(async (_, ctx) =>
            {
                ctx.Games.AddRange(NewGame(tag + " Safe", false), NewGame(tag + " Adult", true));
                return await ctx.SaveChangesAsync();
            });

            var hidden = await WithRepo((repo, _) => repo.GetGames(search: tag));
            var shown = await WithRepo((repo, _) => repo.GetGames(search: tag, includeAdult: true));

            hidden.Items.Select(g => g.Name).Should().Equal(tag + " Safe");
            hidden.TotalCount.Should().Be(1);
            shown.Items.Select(g => g.Name).Should().BeEquivalentTo(new[] { tag + " Safe", tag + " Adult" });
        }

        [Fact]
        public async Task GetPopularGames_LeavesOutAdultGames_UnlessIncluded()
        {
            const long type = 987;
            var safe = NewGame("Popular safe", false);
            var adult = NewGame("Popular adult", true);
            await WithRepo(async (_, ctx) =>
            {
                ctx.Games.AddRange(safe, adult);
                foreach (var (game, score) in new[] { (safe, 1m), (adult, 2m) })
                    ctx.Popularities.Add(new SavePoint.Entities.Popularity.Popularity
                    {
                        Id = Guid.NewGuid(), GameId = game.Id, PopularityType = type, PopularityScore = score,
                        CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
                    });
                return await ctx.SaveChangesAsync();
            });

            var hidden = await WithRepo((repo, _) => repo.GetPopularGames((int)type));
            var shown = await WithRepo((repo, _) => repo.GetPopularGames((int)type, includeAdult: true));

            hidden.Items.Select(g => g.Id).Should().Equal(safe.Id);
            shown.Items.Select(g => g.Id).Should().Equal(adult.Id, safe.Id);
        }

        [Fact]
        public async Task SetAdultByExternalIds_FlagsOnlyTheGivenGames()
        {
            var baseId = Random.Shared.NextInt64(800_000_000, 899_999_999);
            await WithRepo(async (_, ctx) =>
            {
                ctx.Games.AddRange(NewGame("Ext A", false, baseId), NewGame("Ext B", false, baseId + 1), NewGame("Ext C", true, baseId + 2));
                return await ctx.SaveChangesAsync();
            });

            var updated = await WithRepo((repo, _) => repo.SetAdultByExternalIdsAsync(new[] { baseId, baseId + 2 }));

            updated.Should().Be(1); // C was already adult
            var flags = await WithRepo((_, ctx) => ctx.Games.AsNoTracking()
                .Where(g => g.ExternalId >= baseId && g.ExternalId <= baseId + 2)
                .OrderBy(g => g.ExternalId).Select(g => g.IsAdult).ToListAsync());
            flags.Should().Equal(true, false, true);
        }

        [Fact]
        public async Task SteamOnlyGames_CanBeListedAndFlaggedByAppId()
        {
            var appId = Random.Shared.Next(10_000_000, 19_000_000);
            await WithRepo(async (_, ctx) =>
            {
                ctx.Games.Add(NewGame("Steam only", false, null, appId));
                return await ctx.SaveChangesAsync();
            });

            (await WithRepo((repo, _) => repo.GetSteamOnlyAppIdsAsync())).Should().Contain(appId);
            (await WithRepo((repo, _) => repo.SetAdultBySteamAppIdsAsync(new[] { appId }))).Should().Be(1);
            (await WithRepo((_, ctx) => ctx.Games.AsNoTracking().Where(g => g.SteamAppId == appId).Select(g => g.IsAdult).SingleAsync()))
                .Should().BeTrue();
        }

        [Fact]
        public async Task InsertOrUpdate_KeepsAnExistingAdultFlag()
        {
            var externalId = Random.Shared.NextInt64(700_000_000, 799_999_999);
            await WithRepo(async (repo, _) => { await repo.InsertOrUpdateAsync(NewGame("Sticky", true, externalId)); return 0; });

            // A later IGDB update without the adult signals doesn't clear the flag.
            await WithRepo(async (repo, _) => { await repo.InsertOrUpdateAsync(NewGame("Sticky v2", false, externalId)); return 0; });

            var game = await WithRepo((_, ctx) => ctx.Games.AsNoTracking().SingleAsync(g => g.ExternalId == externalId));
            game.Name.Should().Be("Sticky v2");
            game.IsAdult.Should().BeTrue();
        }
    }
}
