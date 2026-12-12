using SavePoint.DAL.Repositories;
using SavePoint.Entities.Games;
using SavePoint.Entities.Psn;
using SavePoint.Entities.Users;
using SavePoint.IntegrationTests.Fixtures;

namespace SavePoint.IntegrationTests.Database
{
    public class PsnLibraryRepositoryTests : IClassFixture<WebApplicationFixture>
    {
        private readonly WebApplicationFixture _factory;

        public PsnLibraryRepositoryTests(WebApplicationFixture factory) => _factory = factory;

        private static ApplicationUser NewUser(string? psnAccountId = null)
        {
            var name = "psn" + Guid.NewGuid().ToString("N")[..12];
            return new ApplicationUser { UserName = name, NormalizedUserName = name.ToUpperInvariant(), Email = name + "@example.com", PsnAccountId = psnAccountId };
        }

        private static PsnLibraryGame Row(string name, string? np, params string[] titleIds) => new()
        {
            Name = name, NpCommunicationId = np, Platform = "PS4",
            Titles = titleIds.Select(t => new PsnLibraryTitle { TitleId = t, PlaytimeMinutes = 10 }).ToList(),
        };

        private async Task<string> CreateUserAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = NewUser("acc");
            context.Users.Add(user);
            await context.SaveChangesAsync();
            return user.Id;
        }

        [Fact]
        public async Task Replace_WithMismatchedAccount_WritesNothing()
        {
            var userId = await CreateUserAsync();

            using var scope = _factory.Services.CreateScope();
            var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
            var written = await repo.ReplaceForUserAsync(userId, "someone-else", new[] { Row("A", "NPWR1", "CUSA10") });

            written.Should().BeFalse();
            (await repo.GetForUserAsync(userId)).Should().BeEmpty();
            (await repo.GetLinkAsync(userId)).LastImportAt.Should().BeNull();
        }

        /// <summary>Like Npgsql's EnableRetryOnFailure: retries, so hand-started transactions must go through ExecuteAsync.</summary>
        private sealed class RetryingStrategy(Microsoft.EntityFrameworkCore.Storage.ExecutionStrategyDependencies deps) : Microsoft.EntityFrameworkCore.Storage.ExecutionStrategy(deps, 3, TimeSpan.FromMilliseconds(10))
        {
            protected override bool ShouldRetryOn(Exception exception) => false;
        }

        [Fact]
        public async Task Replace_UnderRetryingExecutionStrategy_Works()
        {
            var userId = await CreateUserAsync();

            using var scope = _factory.Services.CreateScope();
            var connection = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetDbConnection();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection, o => o.ExecutionStrategy(d => new RetryingStrategy(d)))
                .Options;
            await using var context = new ApplicationDbContext(options);
            var repo = new PsnLibraryRepository(context);

            var written = await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("A", "NPWR1", "CUSA10") });

            written.Should().BeTrue();
            (await repo.GetForUserAsync(userId)).Should().ContainSingle();
        }

        [Fact]
        public async Task Replace_StillLinked_StampsTheUserRow()
        {
            var userId = await CreateUserAsync();

            using var scope = _factory.Services.CreateScope();
            var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
            var written = await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("A", "NPWR1", "CUSA10") });

            written.Should().BeTrue();
            (await repo.GetLinkAsync(userId)).LastImportAt.Should().NotBeNull();
        }

        [Fact]
        public async Task Replace_TwoIncomingRowsClaimingOneExistingRow_KeepsBoth()
        {
            var userId = await CreateUserAsync();
            using var scope = _factory.Services.CreateScope();
            var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("Both", null, "CUSA1", "CUSA2") });
            var first = Row("One", null, "CUSA1");
            var second = Row("Two", null, "CUSA2");
            second.Titles.First().PlaytimeMinutes = 77;
            await repo.ReplaceForUserAsync(userId, "acc", new[] { first, second });

            var rows = await repo.GetForUserAsync(userId);
            rows.Select(r => r.Name).Should().BeEquivalentTo(new[] { "One", "Two" });
            rows.Single(r => r.Name == "Two").Titles.Should().ContainSingle().Which.PlaytimeMinutes.Should().Be(77);
        }

        [Fact]
        public async Task Replace_InsertsUpdatesAndDeletes()
        {
            var userId = await CreateUserAsync();

            using (var scope = _factory.Services.CreateScope())
            {
                var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("A", "NPWR1", "CUSA10"), Row("B", null, "CUSA1") });
            }

            List<PsnLibraryGame> first;
            using (var scope = _factory.Services.CreateScope())
            {
                var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                first = await repo.GetForUserAsync(userId);
            }
            first.Should().HaveCount(2);
            var aId = first.Single(r => r.Name == "A").Id;

            var updated = Row("A", "NPWR1", "CUSA10");
            updated.TrophyProgress = 50;
            using (var scope = _factory.Services.CreateScope())
            {
                var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
                await repo.ReplaceForUserAsync(userId, "acc", new[] { updated, Row("C", "NPWR3", "CUSA3") });
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var repo = new PsnLibraryRepository(context);
                var rows = await repo.GetForUserAsync(userId);
                rows.Select(r => r.Name).Should().BeEquivalentTo(new[] { "A", "C" });
                var a = rows.Single(r => r.Name == "A");
                a.Id.Should().Be(aId);
                a.TrophyProgress.Should().Be(50);
                a.Titles.Should().ContainSingle().Which.TitleId.Should().Be("CUSA10");
                (await context.PsnLibraryTitles.AsNoTracking().Where(t => t.UserId == userId).Select(t => t.TitleId).ToListAsync())
                    .Should().BeEquivalentTo(new[] { "CUSA10", "CUSA3" });
            }
        }

        [Fact]
        public async Task Replace_MatchesRowsWithoutTrophySetsByTitleId()
        {
            var userId = await CreateUserAsync();
            using var scope = _factory.Services.CreateScope();
            var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());

            await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("B", null, "CUSA1") });
            var id = (await repo.GetForUserAsync(userId)).Single().Id;
            await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("B renamed", null, "CUSA1", "CUSA2") });

            var rows = await repo.GetForUserAsync(userId);
            rows.Should().ContainSingle().Which.Id.Should().Be(id);
            rows[0].Name.Should().Be("B renamed");
            rows[0].Titles.Should().HaveCount(2);
        }

        [Fact]
        public async Task DeletingCatalogueGame_LeavesRowUnmatched()
        {
            var userId = await CreateUserAsync();
            var game = new Game { Id = Guid.NewGuid(), ExternalId = Random.Shared.NextInt64(900_000_000, 999_999_999), Name = "Catalogue", ReleaseDate = DateTime.UtcNow };

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                context.Games.Add(game);
                await context.SaveChangesAsync();
                var row = Row("Matched", "NPWR9", "CUSA9");
                row.GameId = game.Id;
                await new PsnLibraryRepository(context).ReplaceForUserAsync(userId, "acc", new[] { row });
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                context.Games.Remove(await context.Games.SingleAsync(g => g.Id == game.Id));
                await context.SaveChangesAsync();
            }

            using (var scope = _factory.Services.CreateScope())
            {
                var rows = await new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()).GetForUserAsync(userId);
                rows.Should().ContainSingle().Which.GameId.Should().BeNull();
            }
        }

        [Fact]
        public async Task SamePsnAccount_CanBeLinkedByTwoUsers()
        {
            var accountId = Random.Shared.NextInt64(1_000_000_000, 9_000_000_000).ToString();
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            context.Users.AddRange(NewUser(accountId), NewUser(accountId));

            var act = async () => await context.SaveChangesAsync();

            await act.Should().NotThrowAsync();
            (await context.Users.CountAsync(u => u.PsnAccountId == accountId)).Should().Be(2);
        }

        [Fact]
        public async Task SetGameIds_OnlyFillsThisUsersUnmatchedRows()
        {
            var userId = await CreateUserAsync();
            Guid gameId;
            using (var setup = _factory.Services.CreateScope())
            {
                var context = setup.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var game = new Game { Name = "Matched later " + Guid.NewGuid().ToString("N")[..6] };
                context.Games.Add(game);
                await context.SaveChangesAsync();
                gameId = game.Id;
            }

            using var scope = _factory.Services.CreateScope();
            var repo = new PsnLibraryRepository(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
            await repo.ReplaceForUserAsync(userId, "acc", new[] { Row("A", "NPWR1", "CUSA10") });
            var rowId = (await repo.GetForUserAsync(userId)).Single().Id;

            (await repo.SetGameIdsAsync("someone-else", new Dictionary<Guid, Guid> { [rowId] = gameId })).Should().Be(0);
            (await repo.SetGameIdsAsync(userId, new Dictionary<Guid, Guid> { [rowId] = gameId })).Should().Be(1);

            (await repo.GetForUserAsync(userId)).Single().GameId.Should().Be(gameId);
        }
    }
}
