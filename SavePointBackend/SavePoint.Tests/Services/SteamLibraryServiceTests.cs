using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Steam;

namespace SavePoint.Tests.Services
{
    public class SteamLibraryServiceTests
    {
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<ISteamLibraryRepository> _library = new();
        private readonly Mock<IIGDBImportService> _igdb = new();
        private readonly Mock<IBackgroundJobClient> _jobs = new();
        private readonly Mock<ISteamStoreImportService> _steamStore = new();
        private readonly SteamLibraryService _service;
        private List<SteamLibraryGame> _synced = new();
        private bool? _removedMissing;

        public SteamLibraryServiceTests()
        {
            _service = new SteamLibraryService(_games.Object, _library.Object, _igdb.Object, _jobs.Object, _steamStore.Object,
                NullLogger<SteamLibraryService>.Instance);
            _library.Setup(r => r.SyncAsync("u1", It.IsAny<IReadOnlyCollection<SteamLibraryGame>>(), It.IsAny<bool>()))
                .Callback((string _, IReadOnlyCollection<SteamLibraryGame> e, bool remove) => { _synced = e.ToList(); _removedMissing = remove; })
                .ReturnsAsync((string _, IReadOnlyCollection<SteamLibraryGame> e, bool _) => e.Count);
        }

        private static SteamOwnedGame Owned(int appId, int minutes = 0) => new() { AppId = appId, PlaytimeMinutes = minutes };

        [Fact]
        public async Task Import_AllKnown_SyncsLibraryWithPlaytimeAndQueuesNothing()
        {
            var g1 = Guid.NewGuid();
            var g2 = Guid.NewGuid();
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = g1, [20] = g2 });

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { Owned(10, 90), Owned(20), Owned(20) });

            result.Should().BeEquivalentTo(new { Owned = 2, Matched = 2, Added = 2, LookingUp = 0 });
            _removedMissing.Should().BeTrue();
            _synced.Single(e => e.GameId == g1).PlaytimeMinutes.Should().Be(90);
            _igdb.Verify(s => s.LinkSteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()), Times.Never);
            _jobs.Verify(j => j.Create(It.IsAny<Job>(), It.IsAny<IState>()), Times.Never);
        }

        [Fact]
        public async Task Import_Unknown_LooksThemUpOnIgdbAndMatchesAgain()
        {
            var g1 = Guid.NewGuid();
            var g2 = Guid.NewGuid();
            _games.SetupSequence(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = g1 })
                .ReturnsAsync(new Dictionary<int, Guid> { [30] = g2 });
            _igdb.Setup(s => s.LinkSteamAppIdsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 30, 40 }))))
                .ReturnsAsync(1);

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { Owned(10), Owned(30), Owned(40) });

            result.Matched.Should().Be(2);
            _synced.Select(e => e.GameId).Should().BeEquivalentTo(new[] { g1, g2 });
        }

        [Fact]
        public async Task Import_IgdbFails_StillImportsWhatIsKnown()
        {
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = Guid.NewGuid() });
            _igdb.Setup(s => s.LinkSteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()))
                .ThrowsAsync(new HttpRequestException("down"));

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { Owned(10), Owned(99) });

            result.Matched.Should().Be(1);
            result.Added.Should().Be(1);
        }

        [Fact]
        public async Task Import_StillMissing_QueuesBackgroundImportForJustThose()
        {
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = Guid.NewGuid() });

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { Owned(10), Owned(98), Owned(99) });

            result.LookingUp.Should().Be(2);
            _jobs.Verify(j => j.Create(
                It.Is<Job>(job => job.Method.Name == nameof(ISteamLibraryService.ImportMissingGamesAsync)
                    && (string)job.Args[0] == "u1"
                    && ((SteamOwnedGame[])job.Args[1]).Select(g => g.AppId).SequenceEqual(new[] { 98, 99 })),
                It.IsAny<IState>()), Times.Once);
        }

        [Fact]
        public async Task MissingGamesJob_IgdbThenSteamStore_AddsWithoutRemovingOthers()
        {
            var g98 = Guid.NewGuid();
            var g99 = Guid.NewGuid();
            _library.Setup(r => r.IsLinkedAsync("u1")).ReturnsAsync(true);
            _igdb.Setup(s => s.ImportGamesBySteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>())).ReturnsAsync(1);
            _games.SetupSequence(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [98] = g98 })
                .ReturnsAsync(new Dictionary<int, Guid> { [99] = g99 });
            _steamStore.Setup(s => s.ImportFromSteamStoreAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.SequenceEqual(new[] { 99 })), default))
                .ReturnsAsync(1);

            await _service.ImportMissingGamesAsync("u1", new[] { Owned(98), Owned(99, 30) });

            _removedMissing.Should().BeFalse();
            _synced.Select(e => e.GameId).Should().BeEquivalentTo(new[] { g98, g99 });
            _synced.Single(e => e.GameId == g99).PlaytimeMinutes.Should().Be(30);
        }

        [Fact]
        public async Task MissingGamesJob_NotLinkedAnymore_DoesNothing()
        {
            await _service.ImportMissingGamesAsync("gone", new[] { Owned(98) });

            _igdb.Verify(s => s.ImportGamesBySteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()), Times.Never);
        }
    }
}
