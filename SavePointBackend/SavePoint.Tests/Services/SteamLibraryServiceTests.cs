using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;

namespace SavePoint.Tests.Services
{
    public class SteamLibraryServiceTests
    {
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IUserListRepository> _lists = new();
        private readonly Mock<IUserListService> _listService = new();
        private readonly Mock<IIGDBImportService> _igdb = new();
        private readonly SteamLibraryService _service;
        private readonly Guid _listId = Guid.NewGuid();

        public SteamLibraryServiceTests()
        {
            _service = new SteamLibraryService(_games.Object, _lists.Object, _listService.Object, _igdb.Object,
                NullLogger<SteamLibraryService>.Instance);
            _listService.Setup(s => s.GetOrCreateSteamLibraryListIdAsync("u1")).ReturnsAsync(_listId);
            _lists.Setup(r => r.AddGamesToListAsync(_listId, It.IsAny<IReadOnlyCollection<Guid>>(), UserListService.MaxGamesPerList))
                .ReturnsAsync((Guid _, IReadOnlyCollection<Guid> ids, int _) => ids.Count);
        }

        [Fact]
        public async Task Import_AllKnown_AddsMatchesWithoutAskingIgdb()
        {
            var g1 = Guid.NewGuid();
            var g2 = Guid.NewGuid();
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = g1, [20] = g2 });

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { 10, 20, 20 });

            result.Should().BeEquivalentTo(new { Owned = 2, Matched = 2, Added = 2, ListId = _listId });
            _igdb.Verify(s => s.LinkSteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()), Times.Never);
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

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { 10, 30, 40 });

            result.Owned.Should().Be(3);
            result.Matched.Should().Be(2);
            _lists.Verify(r => r.AddGamesToListAsync(_listId,
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.ToHashSet().SetEquals(new[] { g1, g2 })), UserListService.MaxGamesPerList));
        }

        [Fact]
        public async Task Import_IgdbFails_StillImportsWhatIsKnown()
        {
            var g1 = Guid.NewGuid();
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>()))
                .ReturnsAsync(new Dictionary<int, Guid> { [10] = g1 });
            _igdb.Setup(s => s.LinkSteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()))
                .ThrowsAsync(new HttpRequestException("down"));

            var result = await _service.ImportOwnedGamesAsync("u1", new[] { 10, 99 });

            result.Matched.Should().Be(1);
            result.Added.Should().Be(1);
        }
    }
}
