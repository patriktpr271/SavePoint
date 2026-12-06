using FluentAssertions;
using SavePoint.Common.Helpers;

namespace SavePoint.Tests.Services
{
    public class PsnNamesTests
    {
        [Fact]
        public void Normalise_IgnoresTrademarkSymbolsAndCurlyApostrophes()
        {
            PsnNames.Normalise("Marvel’s Spider-Man 2™").Should().Be(PsnNames.Normalise("Marvel's Spider-Man 2"));
        }

        [Fact]
        public void Normalise_DropsPlatformSuffix()
        {
            PsnNames.Normalise("ASTRO's PLAYROOM (PS5)").Should().Be("astro s playroom");
            PsnNames.Normalise("Hades - PS4 & PS5").Should().Be("hades");
            PsnNames.Normalise("Hades PS4").Should().Be("hades");
        }

        [Fact]
        public void IsTitleId_RejectsTrailingNewline()
        {
            PsnNames.IsTitleId("CUSA12345").Should().BeTrue();
            PsnNames.IsTitleId("CUSA12345\n").Should().BeFalse();
        }

        [Fact]
        public void Normalise_KeepsDifferentGamesApart()
        {
            PsnNames.Normalise("Hades").Should().NotBe(PsnNames.Normalise("Hades II"));
        }

        [Theory]
        [InlineData("UP9000-CUSA00552_00-THELASTOFUS00000", "CUSA00552")]
        [InlineData("EP9000-PPSA01234_00-SOMETHINGPS500000", "PPSA01234")]
        [InlineData("UP9000-NOTHINGHERE_00-THELASTOFUS00000", null)]
        [InlineData("PPSA01234_00", "PPSA01234")]
        [InlineData("CUSA00552_00", "CUSA00552")]
        [InlineData("CUSA00552", "CUSA00552")]
        [InlineData("", null)]
        public void TitleIdFromStoreId_ExtractsTitleId(string uid, string? expected)
        {
            PsnNames.TitleIdFromStoreId(uid).Should().Be(expected);
        }
    }
}
