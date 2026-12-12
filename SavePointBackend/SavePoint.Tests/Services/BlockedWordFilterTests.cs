using FluentAssertions;
using SavePoint.BusinessLogic.Services.Moderation;

namespace SavePoint.Tests.Services
{
    public class BlockedWordFilterTests
    {
        [Theory]
        [InlineData("fuck this game")]
        [InlineData("MOTHERFUCKER")]
        [InlineData("F.U.C.K")]
        [InlineData("f u c k you")]
        [InlineData("fuuuuuck")]
        [InlineData("sh1t list")]
        [InlineData("b1tch games")]
        [InlineData("@$$hole")]
        [InlineData("kill yourself")]
        [InlineData("Kurva jó játékok")]
        [InlineData("KÖCSÖG lista")]
        [InlineData("faszság")]
        [InlineData("lófasz")]
        [InlineData("baszd meg")]
        [InlineData("geciség")]
        [InlineData("picsába")]
        public void Blocks_offensive_text(string text)
        {
            BlockedWordFilter.ContainsBlockedWord(text).Should().BeTrue();
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("Co-op games for the weekend")]
        [InlineData("Scunthorpe United classics")]
        [InlineData("Viva Piñata and friends")]
        [InlineData("Moby Dick adaptations")]
        [InlineData("Kick-Ass")]
        [InlineData("Games set in Niger")]
        [InlineData("Assassin's Creed ranking")]
        [InlineData("Classic cocktail party games")]
        [InlineData("Hitman games")]
        [InlineData("Best shooters of 2026")]
        [InlineData("Left 4 Dead and other zombie games")]
        [InlineData("Basszusgitáros játékok")]
        [InlineData("Szarvasvadász játékok")]
        [InlineData("Szárnyas hősök")]
        [InlineData("Kedvenc RPG-im")]
        public void Allows_ordinary_text(string? text)
        {
            BlockedWordFilter.ContainsBlockedWord(text).Should().BeFalse();
        }

        [Fact]
        public void Normalize_removes_accents_undoes_leetspeak_and_joins_spelled_letters()
        {
            BlockedWordFilter.Normalize("Ő 3l1t3 L-I-S-T, ok").Should().Be("o elite list ok");
        }
    }
}
