using FluentAssertions;
using SavePoint.BusinessLogic.Services.Psn;
using SavePoint.Common.Dtos.Games;
using SavePoint.Entities.Games;
using SavePoint.Entities.Psn;

namespace SavePoint.Tests.Services
{
    public class PsnLibraryCardsTests
    {
        private static GameCardDto ToCard(Game g) => new() { Id = g.Id, Name = g.Name };

        private static PsnLibraryGame Row(string platform, int? progress, Game? game = null, int? platinum = 0,
            DateTime? trophiesUpdated = null, string name = "Row", params PsnLibraryTitle[] titles) => new()
        {
            Name = name,
            Platform = platform,
            TrophyProgress = progress,
            EarnedPlatinum = platinum,
            TrophiesUpdatedAt = trophiesUpdated,
            GameId = game?.Id,
            Game = game,
            Titles = titles.ToList(),
        };

        private static PsnLibraryTitle Title(int? minutes, DateTime? lastPlayed) =>
            new() { TitleId = Guid.NewGuid().ToString(), PlaytimeMinutes = minutes, LastPlayedAt = lastPlayed };

        [Fact]
        public void Group_Ps4AndPs5ListsOfSameGame_OneCard()
        {
            var game = new Game { Id = Guid.NewGuid(), Name = "Horizon" };
            var rows = new List<PsnLibraryGame>
            {
                Row("PS4", 40, game, 0, null, "Horizon", Title(60, null)),
                Row("PS5", 100, game, 1, null, "Horizon", Title(30, null)),
            };

            var cards = PsnLibraryCards.Group(rows, ToCard);

            var card = cards.Should().ContainSingle().Subject;
            card.GameId.Should().Be(game.Id);
            card.Game!.Name.Should().Be("Horizon");
            card.TrophyProgress.Should().Be(100);
            card.Platinum.Should().BeTrue();
            card.PlaytimeMinutes.Should().Be(90);
            card.Platforms.Should().Equal("PS5", "PS4");
        }

        [Fact]
        public void Group_UnmatchedRows_StayApart_AndSortByLastPlayed()
        {
            var old = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var recent = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);
            var rows = new List<PsnLibraryGame>
            {
                Row("PS4", 5, null, 0, null, "Never"),
                Row("PS4", 5, null, 0, null, "Old", Title(null, old)),
                Row("PS5", 5, null, 0, null, "Recent", Title(10, recent)),
                Row("PS3", 5, null, 0, old.AddDays(10), "TrophyOnly"),
            };

            var cards = PsnLibraryCards.Group(rows, ToCard);

            cards.Select(c => c.Name).Should().Equal("Recent", "TrophyOnly", "Old", "Never");
            cards.Should().OnlyContain(c => c.GameId == null && c.Game == null);
            cards.Single(c => c.Name == "Old").PlaytimeMinutes.Should().BeNull();
            cards.Single(c => c.Name == "TrophyOnly").LastPlayedAt.Should().Be(old.AddDays(10));
        }
    }
}
