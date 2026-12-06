using FluentAssertions;
using SavePoint.BusinessLogic.Services.Psn;
using SavePoint.Common.Dtos.Psn;

namespace SavePoint.Tests.Services
{
    public class PsnLibraryMergerTests
    {
        private static readonly PsnTrophyCounts Zero = new(0, 0, 0, 0);

        private static PsnTrophyTitle Trophy(string npwr, string platform, string name = "Game", int progress = 10) =>
            new(npwr, "trophy2", name, null, platform, progress, Zero, Zero, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        private static PsnPlayedTitle Played(string titleId, string platform, int? minutes, string name = "Game") =>
            new(titleId, name, null, platform, minutes, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        private static readonly Dictionary<string, string> NoLists = new();

        [Fact]
        public void Merge_CrossGenListWithTwoTitles_IsOneRowWithBothTitles()
        {
            var rows = PsnLibraryMerger.Merge("u1",
                new[] { Trophy("NPWR1", "PS5") },
                new[] { Played("CUSA1", "PS4", 60), Played("PPSA1", "PS5", 30) },
                new Dictionary<string, string> { ["CUSA1"] = "NPWR1", ["PPSA1"] = "NPWR1" });

            rows.Should().ContainSingle();
            var row = rows[0];
            row.UserId.Should().Be("u1");
            row.NpCommunicationId.Should().Be("NPWR1");
            row.GameId.Should().BeNull();
            row.Titles.Should().HaveCount(2);
            row.Titles.Single(t => t.TitleId == "CUSA1").PlaytimeMinutes.Should().Be(60);
            row.Titles.Single(t => t.TitleId == "PPSA1").PlaytimeMinutes.Should().Be(30);
            row.Titles.Should().OnlyContain(t => t.UserId == "u1");
        }

        [Fact]
        public void Merge_OversizedIds_AreSkipped_AndOddValuesClamped()
        {
            var tooLongList = Trophy(new string('N', 33), "PS4", "Long list");
            var oddService = Trophy("NPWR2", "PS4", "Odd service") with { NpServiceName = "trophy-xyz" };
            var oddPlatform = Trophy("NPWR3", "PS9-SOMETHING", "Odd platform");

            var act = () => PsnLibraryMerger.Merge("u1",
                new[] { tooLongList, oddService, oddPlatform },
                new[] { Played("CUSA00001_00_TOO_LONG", "PS4", 5, "Long title"), Played("CUSA2", "ps4_videoservice_web_app", 5, "App") },
                NoLists);

            var rows = act.Should().NotThrow().Subject;
            rows.Select(r => r.Name).Should().BeEquivalentTo(new[] { "Odd platform", "App" });
            rows.Single(r => r.Name == "Odd platform").Platform.Should().BeEmpty();
            rows.Single(r => r.Name == "App").Platform.Should().BeEmpty();
            rows.Should().OnlyContain(r => r.Platform.Length <= 8);
        }

        [Fact]
        public void Merge_Ps3ListWithoutTitle_AndPlayedTitleWithoutList_AreBothRows()
        {
            var rows = PsnLibraryMerger.Merge("u1",
                new[] { Trophy("NPWR9", "PS3", "Old") },
                new[] { Played("CUSA7", "PS4", 15, "New") },
                NoLists);

            rows.Should().HaveCount(2);
            var ps3 = rows.Single(r => r.NpCommunicationId == "NPWR9");
            ps3.Titles.Should().BeEmpty();
            ps3.Platform.Should().Be("PS3");
            var played = rows.Single(r => r.NpCommunicationId == null);
            played.Name.Should().Be("New");
            played.Platform.Should().Be("PS4");
            played.Titles.Should().ContainSingle().Which.TitleId.Should().Be("CUSA7");
        }

        [Fact]
        public void Merge_DuplicatesAcrossPages_Collapse()
        {
            var rows = PsnLibraryMerger.Merge("u1",
                new[] { Trophy("NPWR1", "PS4", "First", 10), Trophy("NPWR1", "PS4", "Second", 90) },
                new[] { Played("CUSA1", "PS4", 5), Played("CUSA1", "PS4", 99) },
                new Dictionary<string, string> { ["CUSA1"] = "NPWR1" });

            rows.Should().ContainSingle();
            rows[0].Name.Should().Be("First");
            rows[0].TrophyProgress.Should().Be(10);
            rows[0].Titles.Should().ContainSingle().Which.PlaytimeMinutes.Should().Be(5);
        }

        [Fact]
        public void Merge_TrophiesPrivate_RowsFromPlayedOnly()
        {
            var rows = PsnLibraryMerger.Merge("u1", null,
                new[] { Played("CUSA1", "PS4", 60), Played("PPSA1", "PS5", 30) }, NoLists);

            rows.Should().HaveCount(2);
            rows.Should().OnlyContain(r => r.NpCommunicationId == null && r.TrophyProgress == null);
        }

        [Fact]
        public void Merge_HistoryPrivate_RowsFromTrophiesOnly()
        {
            var rows = PsnLibraryMerger.Merge("u1",
                new[] { Trophy("NPWR1", "PS4"), Trophy("NPWR2", "PS5") }, null, NoLists);

            rows.Should().HaveCount(2);
            rows.Should().OnlyContain(r => r.Titles.Count == 0);
            rows[0].TrophyProgress.Should().Be(10);
            rows[0].NpServiceName.Should().Be("trophy2");
            rows[0].TrophiesUpdatedAt.Should().Be(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }
    }
}
