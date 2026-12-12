using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Psn;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Psn;

namespace SavePoint.Tests.Services
{
    public class PsnLibraryServiceTests
    {
        private readonly Mock<IPsnClient> _client = new();
        private readonly Mock<IPsnLibraryRepository> _library = new();
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IIGDBImportService> _igdb = new();
        private readonly Mock<IBackgroundJobClient> _jobs = new();
        private readonly PsnLibraryService _service;
        private List<PsnLibraryGame>? _replaced;

        private static readonly PsnTrophyCounts Zero = new(0, 0, 0, 0);

        public PsnLibraryServiceTests()
        {
            _service = new PsnLibraryService(_client.Object, _library.Object, _games.Object, _igdb.Object, _jobs.Object,
                new MemoryCache(new MemoryCacheOptions()), NullLogger<PsnLibraryService>.Instance);
            _client.SetupGet(c => c.Available).Returns(true);
            _library.Setup(r => r.ReplaceForUserAsync("u1", It.IsAny<string>(), It.IsAny<IReadOnlyCollection<PsnLibraryGame>>()))
                .Callback((string _, string _, IReadOnlyCollection<PsnLibraryGame> rows) => _replaced = rows.ToList())
                .ReturnsAsync(true);
            _library.Setup(r => r.SetImportResultAsync("u1", It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string?>()))
                .ReturnsAsync(true);
            _games.Setup(g => g.GetIdsByPsnTitleIdsAsync(It.IsAny<IEnumerable<string>>())).ReturnsAsync(new Dictionary<string, Guid>());
            _games.Setup(g => g.GetPlayStationIdsByNormalisedNameAsync(It.IsAny<IEnumerable<string>>())).ReturnsAsync(new Dictionary<string, Guid>());
        }

        private static PsnResult<T> Ok<T>(T value) => new(PsnStatus.Ok, value);
        private static PsnResult<T> Status<T>(PsnStatus s) => new(s, default);

        private void SetupLookup(PsnStatus titles, PsnStatus played, string onlineId = "Some_User")
        {
            _client.Setup(c => c.FindProfileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok(new PsnProfile("acc1", onlineId, "https://avatar")));
            _client.Setup(c => c.GetTrophyTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(titles == PsnStatus.Ok ? Ok<IReadOnlyList<PsnTrophyTitle>>(new List<PsnTrophyTitle>()) : Status<IReadOnlyList<PsnTrophyTitle>>(titles));
            _client.Setup(c => c.GetPlayedTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(played == PsnStatus.Ok ? Ok<IReadOnlyList<PsnPlayedTitle>>(new List<PsnPlayedTitle>()) : Status<IReadOnlyList<PsnPlayedTitle>>(played));
            _client.Setup(c => c.GetTrophySummaryAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok(new PsnTrophySummary(100, 50, 3, new PsnTrophyCounts(1, 2, 3, 4))));
        }

        private void VerifyImportQueued(Times times) =>
            _jobs.Verify(j => j.Create(It.Is<Job>(job => job.Method.Name == nameof(IPsnLibraryService.ImportAsync)), It.IsAny<IState>()), times);

        [Fact]
        public async Task Link_TrimsName_AndStoresPsnSpelling()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);

            var outcome = await _service.LinkAsync("u1", "  some_user ");

            outcome.Should().Be(PsnLinkOutcome.Linked);
            _client.Verify(c => c.FindProfileAsync("some_user", It.IsAny<CancellationToken>()), Times.Once);
            _library.Verify(r => r.SetLinkAsync("u1", It.Is<PsnUserLink>(l =>
                l.AccountId == "acc1" && l.OnlineId == "Some_User" && l.AvatarUrl == "https://avatar"
                && l.TrophiesVisible && l.HistoryVisible && l.TrophySummaryJson != null)), Times.Once);
            VerifyImportQueued(Times.Once());
        }

        [Fact]
        public async Task Link_WithNoPreviousAccount_ClearsLeftoverRows()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(((string?)null, (DateTime?)null));

            await _service.LinkAsync("u1", "some_user");

            _library.Verify(r => r.DeleteForUserAsync("u1"), Times.Once);
        }

        [Fact]
        public async Task Link_SameAccountAgain_KeepsRows()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));

            await _service.LinkAsync("u1", "some_user");

            _library.Verify(r => r.DeleteForUserAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task Link_BothPrivate_IsPrivate_AndStoresNothing()
        {
            SetupLookup(PsnStatus.Private, PsnStatus.Private);

            var outcome = await _service.LinkAsync("u1", "some_user");

            outcome.Should().Be(PsnLinkOutcome.Private);
            _library.Verify(r => r.SetLinkAsync(It.IsAny<string>(), It.IsAny<PsnUserLink>()), Times.Never);
            VerifyImportQueued(Times.Never());
        }

        [Fact]
        public async Task Link_OnlyHistoryPrivate_Links_WithHistoryHidden()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Private);

            var outcome = await _service.LinkAsync("u1", "some_user");

            outcome.Should().Be(PsnLinkOutcome.Linked);
            _library.Verify(r => r.SetLinkAsync("u1", It.Is<PsnUserLink>(l => l.TrophiesVisible && !l.HistoryVisible)), Times.Once);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("12345678901234567")]
        public async Task Link_TooLongOrEmptyName_IsNotFound_WithoutCallingPsn(string name)
        {
            var outcome = await _service.LinkAsync("u1", name);

            outcome.Should().Be(PsnLinkOutcome.NotFound);
            _client.Verify(c => c.FindProfileAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RequestImport_WithinTenMinutes_IsRefused()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)DateTime.UtcNow.AddMinutes(-3)));

            (await _service.RequestImportAsync("u1")).Should().BeFalse();
            VerifyImportQueued(Times.Never());

            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)DateTime.UtcNow.AddMinutes(-11)));

            (await _service.RequestImportAsync("u1")).Should().BeTrue();
            VerifyImportQueued(Times.Once());
        }

        private static PsnTrophyTitle TrophyTitle(string np, string name) =>
            new(np, "trophy", name, null, "PS4", 10, Zero, Zero, null);

        private static PsnPlayedTitle Played(string titleId, string name) =>
            new(titleId, name, null, "PS4", 60, null);

        [Fact]
        public async Task Import_MatchesByTitleIdThenName()
        {
            var byId = Guid.NewGuid();
            var byName = Guid.NewGuid();
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _client.Setup(c => c.GetTrophySummaryAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok(new PsnTrophySummary(1, 1, 1, Zero)));
            _client.Setup(c => c.GetTrophyTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophyTitle>>(new[] { TrophyTitle("NPWR1_00", "Alpha"), TrophyTitle("NPWR2_00", "Beta Game™") }));
            _client.Setup(c => c.GetPlayedTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnPlayedTitle>>(new[] { Played("CUSA00001_00", "Alpha"), Played("CUSA00003_00", "Gamma") }));
            _client.Setup(c => c.GetTrophyListIdsAsync("acc1", It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["CUSA00001_00"] = "NPWR1_00" }));
            // The catalogue stores base ids (no _00 suffix).
            _games.Setup(g => g.GetIdsByPsnTitleIdsAsync(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new Dictionary<string, Guid> { ["CUSA00001"] = byId });
            _games.Setup(g => g.GetPlayStationIdsByNormalisedNameAsync(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new Dictionary<string, Guid> { ["beta game"] = byName });

            await _service.ImportAsync("u1");

            _replaced.Should().NotBeNull();
            _replaced!.Should().HaveCount(3);
            _replaced.Single(r => r.Name == "Alpha").GameId.Should().Be(byId);
            _replaced.Single(r => r.Name == "Beta Game™").GameId.Should().Be(byName);
            _replaced.Single(r => r.Name == "Gamma").GameId.Should().BeNull();
            _replaced.Single(r => r.Name == "Alpha").Titles.Single().TitleId.Should().Be("CUSA00001_00");
            _igdb.Verify(i => i.LinkPsnTitleIdsAsync(It.Is<IReadOnlyCollection<string>>(ids => ids.Single() == "CUSA00003")), Times.Once);
            _games.Verify(g => g.GetPlayStationIdsByNormalisedNameAsync(It.IsAny<IEnumerable<string>>()), Times.Once);
            _library.Verify(r => r.SetImportResultAsync("u1", "acc1", It.IsAny<DateTime>(), true, true, It.IsAny<string?>()), Times.Once);
        }

        [Fact]
        public async Task Import_SuffixedTitleIdLinkedByIgdb_IsMatched()
        {
            var linked = Guid.NewGuid();
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _client.Setup(c => c.GetTrophySummaryAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok(new PsnTrophySummary(1, 1, 1, Zero)));
            _client.Setup(c => c.GetTrophyTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophyTitle>>(new List<PsnTrophyTitle>()));
            _client.Setup(c => c.GetPlayedTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnPlayedTitle>>(new[] { Played("PPSA01234_00", "Delta") }));
            _client.Setup(c => c.GetTrophyListIdsAsync("acc1", It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>()));
            _games.SetupSequence(g => g.GetIdsByPsnTitleIdsAsync(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new Dictionary<string, Guid>())
                .ReturnsAsync(new Dictionary<string, Guid> { ["PPSA01234"] = linked });
            _igdb.Setup(i => i.LinkPsnTitleIdsAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(1);

            await _service.ImportAsync("u1");

            _igdb.Verify(i => i.LinkPsnTitleIdsAsync(It.Is<IReadOnlyCollection<string>>(ids => ids.Single() == "PPSA01234")), Times.Once);
            _replaced!.Single().GameId.Should().Be(linked);
            _replaced!.Single().Titles.Single().TitleId.Should().Be("PPSA01234_00");
        }

        [Fact]
        public async Task Import_TokenExpiresMidway_Throws_AndKeepsRows()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            SetupLookup(PsnStatus.Ok, PsnStatus.Unavailable);

            var act = () => _service.ImportAsync("u1");

            await act.Should().ThrowAsync<InvalidOperationException>();
            _library.Verify(r => r.ReplaceForUserAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<PsnLibraryGame>>()), Times.Never);
        }

        [Fact]
        public async Task Import_UnlinkedMeanwhile_WritesNothing()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _library.Setup(r => r.ReplaceForUserAsync("u1", "acc1", It.IsAny<IReadOnlyCollection<PsnLibraryGame>>())).ReturnsAsync(false);

            await _service.ImportAsync("u1");

            _library.Verify(r => r.SetImportResultAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<string?>()), Times.Never);
        }

        [Fact]
        public async Task Import_NotLinked_DoesNothing()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(((string?)null, (DateTime?)null));

            await _service.ImportAsync("u1");

            _client.Verify(c => c.GetTrophyTitlesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Import_PsnNotConfigured_DoesNothing()
        {
            _client.SetupGet(c => c.Available).Returns(false);

            await _service.ImportAsync("u1");

            _client.Verify(c => c.GetTrophyTitlesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _library.Verify(r => r.GetLinkAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task RequestImport_TwiceBackToBack_SecondIsRefused()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));

            (await _service.RequestImportAsync("u1")).Should().BeTrue();
            (await _service.RequestImportAsync("u1")).Should().BeFalse();
            VerifyImportQueued(Times.Once());
        }

        [Fact]
        public async Task RequestImport_AfterLink_IsRefused()
        {
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);
            await _service.LinkAsync("u1", "some_user");
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));

            (await _service.RequestImportAsync("u1")).Should().BeFalse();
        }

        [Fact]
        public async Task Status_NotLinked_ReportsImportConfigured()
        {
            var status = await _service.GetStatusAsync("u1");

            status.Linked.Should().BeFalse();
            status.ImportAvailable.Should().BeTrue();
        }

        [Fact]
        public async Task Status_LinkedWithinCooldown_StillReportsImportConfigured()
        {
            _library.Setup(r => r.GetStatusAsync("u1")).ReturnsAsync(new PsnUserLink("acc1", "Some_User", null, DateTime.UtcNow.AddMinutes(-1), true, true, null));
            _library.Setup(r => r.GetForUserAsync("u1")).ReturnsAsync(new List<PsnLibraryGame>());

            var status = await _service.GetStatusAsync("u1");

            status.Linked.Should().BeTrue();
            status.ImportAvailable.Should().BeTrue();
        }

        [Fact]
        public async Task Library_NotLinked_IsEmpty()
        {
            (await _service.GetLibraryAsync("u1")).Should().BeEmpty();
            _library.Verify(r => r.GetForUserAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task GameTrophies_FailedList_IsNotCached()
        {
            SetupGameRows(("NPWR5_00", "PS5"));
            _client.SetupSequence(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Status<IReadOnlyList<PsnTrophy>>(PsnStatus.Unavailable))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophy>>(new[] { Trophy(1, "A", true, DateTime.UtcNow) }));

            var first = await _service.GetGameTrophiesAsync("u1", _gameId);
            var second = await _service.GetGameTrophiesAsync("u1", _gameId);

            first.Lists.Single().Unavailable.Should().BeTrue();
            second.Lists.Single().Unavailable.Should().BeFalse();
            _client.Verify(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        // ---- Game trophies ----

        private static PsnTrophy Trophy(int id, string name, bool earned, DateTime? at = null, double? rate = null, bool hidden = false) =>
            new(id, name, "desc " + name, "https://icon/" + id, "bronze", hidden, earned, at, rate);

        private void SetupGameRows(params (string np, string platform)[] lists)
        {
            var gameId = Guid.NewGuid();
            _gameId = gameId;
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _library.Setup(r => r.GetRowsForGameAsync("u1", gameId)).ReturnsAsync(lists.Select(l => new PsnLibraryGame
            {
                UserId = "u1", GameId = gameId, NpCommunicationId = l.np, NpServiceName = "trophy", Name = "G", Platform = l.platform, TrophyProgress = 50,
            }).ToList());
        }

        private Guid _gameId;

        [Fact]
        public async Task GameTrophies_TwoLists_Ps5First_OneFailing_IsMarkedUnavailable()
        {
            SetupGameRows(("NPWR4_00", "PS4"), ("NPWR5_00", "PS5"));
            _client.Setup(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophy>>(new[] { Trophy(1, "A", true, DateTime.UtcNow) }));
            _client.Setup(c => c.GetTitleTrophiesAsync("acc1", "NPWR4_00", "trophy", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Status<IReadOnlyList<PsnTrophy>>(PsnStatus.Unavailable));

            var result = await _service.GetGameTrophiesAsync("u1", _gameId);

            result.InLibrary.Should().BeTrue();
            result.Lists.Select(l => l.Platform).Should().Equal("PS5", "PS4");
            result.Lists[0].Unavailable.Should().BeFalse();
            result.Lists[0].Trophies.Should().HaveCount(1);
            result.Lists[1].Unavailable.Should().BeTrue();
            result.Lists[1].Trophies.Should().BeEmpty();
        }

        [Fact]
        public async Task GameTrophies_HiddenUnearned_IsMasked_AndOrdering()
        {
            SetupGameRows(("NPWR5_00", "PS5"));
            var now = DateTime.UtcNow;
            _client.Setup(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophy>>(new[]
                {
                    Trophy(1, "RareUnearned", false, rate: 2),
                    Trophy(2, "OldEarned", true, now.AddDays(-5), 50),
                    Trophy(3, "SecretUnearned", false, rate: 40, hidden: true),
                    Trophy(4, "NewEarned", true, now.AddDays(-1), 10),
                    Trophy(5, "SecretEarned", true, now.AddDays(-9), 5, hidden: true),
                }));

            var result = await _service.GetGameTrophiesAsync("u1", _gameId);

            var trophies = result.Lists.Single().Trophies;
            trophies.Select(t => t.Id).Should().Equal(4, 2, 5, 3, 1);
            var masked = trophies.Single(t => t.Id == 3);
            masked.Name.Should().Be("Hidden trophy");
            masked.Description.Should().BeNull();
            masked.IconUrl.Should().BeNull();
            trophies.Single(t => t.Id == 5).Name.Should().Be("SecretEarned");
            trophies.Single(t => t.Id == 5).IconUrl.Should().NotBeNull();
            result.Lists.Single().Progress.Should().Be(50);
        }

        [Fact]
        public async Task GameTrophies_SecondCall_UsesCache()
        {
            SetupGameRows(("NPWR5_00", "PS5"));
            _client.Setup(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnTrophy>>(new[] { Trophy(1, "A", true, DateTime.UtcNow) }));

            await _service.GetGameTrophiesAsync("u1", _gameId);
            await _service.GetGameTrophiesAsync("u1", _gameId);

            _client.Verify(c => c.GetTitleTrophiesAsync("acc1", "NPWR5_00", "trophy", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GameTrophies_NotInLibrary_IsNotInLibrary()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _library.Setup(r => r.GetRowsForGameAsync("u1", It.IsAny<Guid>())).ReturnsAsync(new List<PsnLibraryGame>());

            var result = await _service.GetGameTrophiesAsync("u1", Guid.NewGuid());

            result.InLibrary.Should().BeFalse();
            result.Lists.Should().BeEmpty();
        }

        private static PsnLibraryGame StoredRow(string name, params string[] titleIds) => new()
        {
            Id = Guid.NewGuid(), UserId = "u1", Name = name, Platform = "PS5",
            Titles = titleIds.Select(t => new PsnLibraryTitle { TitleId = t }).ToList(),
        };

        [Fact]
        public async Task Import_WithUnmatchedRows_QueuesMissingGamesJob()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            SetupLookup(PsnStatus.Ok, PsnStatus.Ok);
            _client.Setup(c => c.GetPlayedTitlesAsync("acc1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyList<PsnPlayedTitle>>(new[] { Played("PPSA01234_00", "Unknown") }));
            _client.Setup(c => c.GetTrophyListIdsAsync("acc1", It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Ok<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>()));

            await _service.ImportAsync("u1");

            _jobs.Verify(j => j.Create(It.Is<Job>(job => job.Method.Name == nameof(IPsnLibraryService.ImportMissingGamesAsync)), It.IsAny<IState>()), Times.Once);
        }

        [Fact]
        public async Task MissingGames_ByTitleIdThenByName_MatchesRows()
        {
            var byTitle = StoredRow("Alpha", "PPSA00001_00");
            var byName = StoredRow("Overcooked! All You Can Eat", "PPSA00002_00");
            var nowhere = StoredRow("Obscure");
            var alphaGame = Guid.NewGuid();
            var overcookedGame = Guid.NewGuid();
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(("acc1", (DateTime?)null));
            _library.Setup(r => r.GetForUserAsync("u1")).ReturnsAsync(new List<PsnLibraryGame> { byTitle, byName, nowhere });
            _igdb.Setup(i => i.ImportGamesByPsnTitleIdsAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(1);
            _igdb.Setup(i => i.ImportPsnGamesByNamesAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(1);
            _games.Setup(g => g.GetIdsByPsnTitleIdsAsync(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new Dictionary<string, Guid> { ["PPSA00001"] = alphaGame });
            _games.SetupSequence(g => g.GetPlayStationIdsByNormalisedNameAsync(It.IsAny<IEnumerable<string>>()))
                .ReturnsAsync(new Dictionary<string, Guid>())
                .ReturnsAsync(new Dictionary<string, Guid> { ["overcooked all you can eat"] = overcookedGame });
            IReadOnlyDictionary<Guid, Guid>? saved = null;
            _library.Setup(r => r.SetGameIdsAsync("u1", It.IsAny<IReadOnlyDictionary<Guid, Guid>>()))
                .Callback((string _, IReadOnlyDictionary<Guid, Guid> m) => saved = m).ReturnsAsync(2);

            await _service.ImportMissingGamesAsync("u1");

            _igdb.Verify(i => i.ImportGamesByPsnTitleIdsAsync(It.Is<IReadOnlyCollection<string>>(ids =>
                ids.Count == 2 && ids.Contains("PPSA00001") && ids.Contains("PPSA00002"))), Times.Once);
            _igdb.Verify(i => i.ImportPsnGamesByNamesAsync(It.Is<IReadOnlyCollection<string>>(n =>
                n.Count == 2 && n.Contains("Overcooked! All You Can Eat") && n.Contains("Obscure"))), Times.Once);
            saved.Should().BeEquivalentTo(new Dictionary<Guid, Guid> { [byTitle.Id] = alphaGame, [byName.Id] = overcookedGame });
        }

        [Fact]
        public async Task MissingGames_AfterUnlink_DoesNothing()
        {
            _library.Setup(r => r.GetLinkAsync("u1")).ReturnsAsync(((string?)null, (DateTime?)null));

            await _service.ImportMissingGamesAsync("u1");

            _library.Verify(r => r.GetForUserAsync(It.IsAny<string>()), Times.Never);
            _igdb.VerifyNoOtherCalls();
        }
    }
}
