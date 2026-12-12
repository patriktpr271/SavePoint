using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services.Igdb;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;
using Xunit;

namespace SavePoint.Tests.Services.Igdb
{
    public class IgdbFallbackServiceTests
    {
        private readonly Mock<IIgdbSearchClient> _client = new();
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IIGDBImportService> _import = new();

        public IgdbFallbackServiceTests()
        {
            _games.Setup(g => g.GetExistingExternalIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new HashSet<long>());
            _games.Setup(g => g.GetIdsByExternalIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new Dictionary<long, Guid>());
        }

        private IgdbFallbackService Service(int importsPerDay = 500) =>
            new(_client.Object, _games.Object, _import.Object,
                new IgdbOnDemandGate(
                    new IgdbOnDemandOptions { Concurrency = 2, SlotWait = TimeSpan.FromSeconds(5), ImportsPerDay = importsPerDay },
                    TimeProvider.System),
                new IgdbSearchCache(),
                NullLogger<IgdbFallbackService>.Instance);

        private static IReadOnlyList<IgdbSearchHit> Hits(params long[] ids) =>
            ids.Select(id => new IgdbSearchHit(id, $"Game {id}", null, 2001)).ToList();

        [Fact]
        public async Task Search_DropsGamesAlreadyInSavePoint_AndReturnsAtMost10()
        {
            _client.Setup(c => c.SearchAsync("zelda", 20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Hits(Enumerable.Range(1, 14).Select(i => (long)i).ToArray()));
            _games.Setup(g => g.GetExistingExternalIdsAsync(It.IsAny<IEnumerable<long>>())).ReturnsAsync(new HashSet<long> { 2, 5 });

            var result = await Service().SearchAsync("zelda", false, CancellationToken.None);

            result.Status.Should().Be(IgdbFallbackStatus.Ok);
            result.Games.Select(g => g.IgdbId).Should().Equal(1, 3, 4, 6, 7, 8, 9, 10, 11, 12);
        }

        [Fact]
        public async Task Search_SameTermDifferentCase_CallsIgdbOnce()
        {
            _client.Setup(c => c.SearchAsync(It.IsAny<string>(), 20, It.IsAny<CancellationToken>())).ReturnsAsync(Hits(1));
            var service = Service();

            await service.SearchAsync("Zelda", false, CancellationToken.None);
            await service.SearchAsync(" zelda ", false, CancellationToken.None);

            _client.Verify(c => c.SearchAsync(It.IsAny<string>(), 20, It.IsAny<CancellationToken>()), Times.Once);
            _games.Verify(g => g.GetExistingExternalIdsAsync(It.IsAny<IEnumerable<long>>()), Times.Exactly(2));
        }

        [Fact]
        public async Task Search_PassesQuotesAndBackslashesAsSpaces()
        {
            _client.Setup(c => c.SearchAsync(It.IsAny<string>(), 20, It.IsAny<CancellationToken>())).ReturnsAsync(Hits());

            await Service().SearchAsync("a\"b\\c", false, CancellationToken.None);

            _client.Verify(c => c.SearchAsync("a b c", 20, It.IsAny<CancellationToken>()));
        }

        [Theory]
        [InlineData(false, new long[] { 1, 3 })]
        [InlineData(true, new long[] { 1, 2, 3 })]
        public async Task Search_HidesAdultGames_UnlessTheViewerShowsThem(bool includeAdult, long[] expected)
        {
            _client.Setup(c => c.SearchAsync("zelda", 20, It.IsAny<CancellationToken>())).ReturnsAsync(new List<IgdbSearchHit>
            {
                new(1, "Game 1", null, 2001),
                new(2, "Game 2", null, 2001, IsAdult: true),
                new(3, "Game 3", null, 2001),
            });

            var result = await Service().SearchAsync("zelda", includeAdult, CancellationToken.None);

            result.Games.Select(g => g.IgdbId).Should().Equal(expected);
        }

        [Fact]
        public async Task Search_IgdbThrows_ReturnsUnavailable_AndCachesNothing()
        {
            _client.Setup(c => c.SearchAsync(It.IsAny<string>(), 20, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("down"));
            var service = Service();

            (await service.SearchAsync("zelda", false, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.Unavailable);
            await service.SearchAsync("zelda", false, CancellationToken.None);

            _client.Verify(c => c.SearchAsync(It.IsAny<string>(), 20, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task Import_GameAlreadyInSavePoint_ReturnsItsId_WithoutTakingQuota()
        {
            var existing = Guid.NewGuid();
            _games.Setup(g => g.GetIdsByExternalIdsAsync(It.Is<IEnumerable<long>>(ids => ids.Contains(7L))))
                .ReturnsAsync(new Dictionary<long, Guid> { [7] = existing });
            var newId = Guid.NewGuid();
            _import.Setup(i => i.ImportOnDemandGameAsync(8)).ReturnsAsync(newId);
            var service = Service(importsPerDay: 1);

            var result = await service.ImportAsync(7, CancellationToken.None);

            result.Should().Be(new IgdbImportOutcome(IgdbFallbackStatus.Ok, existing));
            _import.Verify(i => i.ImportOnDemandGameAsync(It.IsAny<long>()), Times.Never);
            (await service.ImportAsync(8, CancellationToken.None)).Should().Be(new IgdbImportOutcome(IgdbFallbackStatus.Ok, newId));
        }

        [Fact]
        public async Task Import_NotOnIgdb_ReturnsNotFound()
        {
            _import.Setup(i => i.ImportOnDemandGameAsync(9)).ReturnsAsync((Guid?)null);

            (await Service().ImportAsync(9, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.NotFound);
        }

        [Fact]
        public async Task Import_DailyCapReached_ReturnsQuotaExceeded()
        {
            _import.Setup(i => i.ImportOnDemandGameAsync(It.IsAny<long>())).ReturnsAsync(Guid.NewGuid());
            var service = Service(importsPerDay: 1);

            (await service.ImportAsync(1, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.Ok);
            (await service.ImportAsync(2, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.QuotaExceeded);
        }

        [Fact]
        public async Task Import_FailedImports_DoNotUseUpTheDailyCap()
        {
            _import.Setup(i => i.ImportOnDemandGameAsync(9)).ReturnsAsync((Guid?)null);
            _import.Setup(i => i.ImportOnDemandGameAsync(10)).ThrowsAsync(new HttpRequestException("down"));
            _import.Setup(i => i.ImportOnDemandGameAsync(11)).ReturnsAsync(Guid.NewGuid());
            var service = Service(importsPerDay: 1);

            await service.ImportAsync(9, CancellationToken.None);
            await service.ImportAsync(10, CancellationToken.None);

            (await service.ImportAsync(11, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.Ok);
        }

        [Fact]
        public async Task Import_IgdbThrows_ReturnsUnavailable()
        {
            _import.Setup(i => i.ImportOnDemandGameAsync(It.IsAny<long>())).ThrowsAsync(new HttpRequestException("down"));

            (await Service().ImportAsync(3, CancellationToken.None)).Status.Should().Be(IgdbFallbackStatus.Unavailable);
        }
    }
}
