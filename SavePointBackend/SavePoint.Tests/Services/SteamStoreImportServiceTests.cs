using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Steam;
using SavePoint.Common.Enums;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Games;

namespace SavePoint.Tests.Services
{
    public class SteamStoreImportServiceTests
    {
        private readonly Mock<ISteamStoreClient> _store = new();
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IGenreRepository> _genres = new();
        private readonly Mock<IPlatfromRepository> _platforms = new();
        private readonly Mock<ICompanyRepository> _companies = new();
        private readonly SteamStoreImportService _service;
        private List<Game> _saved = new();

        public SteamStoreImportServiceTests()
        {
            SteamStoreImportService.DelayBetweenRequests = TimeSpan.Zero;
            _service = new SteamStoreImportService(_store.Object, _games.Object, _genres.Object, _platforms.Object,
                _companies.Object, NullLogger<SteamStoreImportService>.Instance);
            _games.Setup(r => r.GetIdsBySteamAppIdsAsync(It.IsAny<IEnumerable<int>>())).ReturnsAsync(new Dictionary<int, Guid>());
            _games.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyCollection<Game>>()))
                .Callback((IReadOnlyCollection<Game> g) => _saved = g.ToList()).Returns(Task.CompletedTask);
            _genres.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<Genre>());
            _platforms.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<Platform>());
            _companies.Setup(r => r.GetByNamesAsync(It.IsAny<IEnumerable<string>>())).ReturnsAsync(new List<Company>());
        }

        private static SteamAppDetails App(int id, string type = "game") => new() { AppId = id, Type = type, Name = $"App {id}" };

        [Fact]
        public async Task OnlyGamesAreCreated()
        {
            _store.Setup(s => s.GetAppDetailsAsync(1, default)).ReturnsAsync(App(1));
            _store.Setup(s => s.GetAppDetailsAsync(2, default)).ReturnsAsync(App(2, "music"));
            _store.Setup(s => s.GetAppDetailsAsync(3, default)).ReturnsAsync((SteamAppDetails?)null);

            var created = await _service.ImportFromSteamStoreAsync(new[] { 1, 2, 3 });

            created.Should().Be(1);
            _saved.Should().ContainSingle().Which.Should().Match<Game>(g => g.SteamAppId == 1 && g.ExternalId == null);
        }

        [Fact]
        public async Task RateLimit_StopsAndKeepsWhatItHas()
        {
            _store.Setup(s => s.GetAppDetailsAsync(1, default)).ReturnsAsync(App(1));
            _store.Setup(s => s.GetAppDetailsAsync(2, default)).ThrowsAsync(new SteamRateLimitedException());

            var created = await _service.ImportFromSteamStoreAsync(new[] { 1, 2, 3 });

            created.Should().Be(1);
            _store.Verify(s => s.GetAppDetailsAsync(3, default), Times.Never);
        }

        [Fact]
        public void ToGame_MapsGenresPlatformsAndCompaniesByName()
        {
            var rpg = Guid.NewGuid();
            var windows = Guid.NewGuid();
            var studio = Guid.NewGuid();
            var app = new SteamAppDetails
            {
                AppId = 42, Type = "game", Name = "Indie RPG", ShortDescription = "Short.",
                CoverUrl = "https://x/library_600x900.jpg", ReleaseDate = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                Genres = { "RPG", "Action" }, Windows = true, Linux = true,
                Developers = { "Tiny Studio" }, Publishers = { "Unknown Publisher" },
            };

            var game = SteamStoreImportService.ToGame(app,
                new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase) { ["Role-playing (RPG)"] = rpg },
                new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase) { ["PC (Microsoft Windows)"] = windows },
                new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase) { ["tiny studio"] = studio });

            game.Name.Should().Be("Indie RPG");
            game.SteamAppId.Should().Be(42);
            game.ExternalId.Should().BeNull();
            game.Rating.Should().Be(0);
            game.GameGenres.Select(g => g.GenreId).Should().Equal(rpg);
            game.GamePlatforms.Select(p => p.PlatformId).Should().Equal(windows);
            game.GameCompanies.Should().ContainSingle().Which.Should().Match<GameCompany>(c => c.CompanyId == studio && c.Role == CompanyRole.Developer);
            game.IsAdult.Should().BeFalse();
        }

        [Theory]
        [InlineData(new[] { 1, 3 }, true)]
        [InlineData(new[] { 1, 2, 5 }, false)]
        public void ToGame_SetsIsAdultFromContentDescriptors(int[] descriptors, bool adult)
        {
            var app = App(7);
            app.ContentDescriptorIds = descriptors.ToList();

            var game = SteamStoreImportService.ToGame(app, new Dictionary<string, Guid>(), new Dictionary<string, Guid>(), new Dictionary<string, Guid>());

            game.IsAdult.Should().Be(adult);
        }

        [Fact]
        public async Task BackfillAdultFlags_FlagsSteamOnlyAdultGames()
        {
            _games.Setup(r => r.GetSteamOnlyAppIdsAsync()).ReturnsAsync(new List<int> { 1, 2, 3 });
            _store.Setup(s => s.GetAppDetailsAsync(1, default)).ReturnsAsync(new SteamAppDetails { AppId = 1, ContentDescriptorIds = { 3 } });
            _store.Setup(s => s.GetAppDetailsAsync(2, default)).ReturnsAsync(new SteamAppDetails { AppId = 2, ContentDescriptorIds = { 1, 2 } });
            _store.Setup(s => s.GetAppDetailsAsync(3, default)).ReturnsAsync((SteamAppDetails?)null);
            IReadOnlyCollection<int>? flagged = null;
            _games.Setup(r => r.SetAdultBySteamAppIdsAsync(It.IsAny<IReadOnlyCollection<int>>()))
                .Callback((IReadOnlyCollection<int> ids) => flagged = ids).ReturnsAsync(1);

            var updated = await _service.BackfillAdultFlagsAsync();

            updated.Should().Be(1);
            flagged.Should().Equal(1);
        }
    }
}
