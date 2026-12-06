using FluentAssertions;
using SavePoint.BusinessLogic.Services.Psn;

namespace SavePoint.Tests.Services
{
    public class PsnNameMatchTests
    {
        [Fact]
        public void Pick_ExactNameIgnoringSymbolsAndPlatformSuffix_ReturnsThatGame()
        {
            var candidates = new[] { (1L, "Overcooked! 2"), (2L, "Overcooked! All You Can Eat"), (3L, "Overcooked") };

            PsnNameMatch.Pick("Overcooked!™ All You Can Eat PS5", candidates).Should().Be(2);
        }

        [Fact]
        public void Pick_OnlySimilarNames_ReturnsNull()
        {
            var candidates = new[] { (1L, "Overcooked! 2"), (3L, "Overcooked") };

            PsnNameMatch.Pick("Overcooked! All You Can Eat", candidates).Should().BeNull();
        }

        [Fact]
        public void Pick_TwoDifferentGamesWithTheSameName_ReturnsNull()
        {
            var candidates = new[] { (1L, "Doom"), (2L, "DOOM") };

            PsnNameMatch.Pick("DOOM", candidates).Should().BeNull();
        }

        [Fact]
        public void Pick_SameGameListedTwice_ReturnsIt()
        {
            PsnNameMatch.Pick("Inside", new[] { (7L, "Inside"), (7L, "INSIDE") }).Should().Be(7);
        }

        [Fact]
        public void Pick_BlankName_ReturnsNull()
        {
            PsnNameMatch.Pick("™", new[] { (1L, "") }).Should().BeNull();
        }
    }
}
