using FluentAssertions;
using IGDB;
using IGDB.Models;
using SavePoint.BusinessLogic.Services;

namespace SavePoint.Tests.Services
{
    public class AdultContentRulesTests
    {
        private static IGDB.Models.Game WithThemes(params Theme[] themes) =>
            new() { Themes = new IdentitiesOrValues<Theme>(themes) };

        private static IGDB.Models.Game WithRatings(params string[] ratings) =>
            new()
            {
                AgeRatings = new IdentitiesOrValues<AgeRating>(ratings
                    .Select(r => new AgeRating { RatingCategory = new IdentityOrValue<AgeRatingCategory>(new AgeRatingCategory { Rating = r }) })
                    .ToArray()),
            };

        [Fact]
        public void EroticTheme_ById_IsAdult() =>
            AdultContentRules.IsAdult(WithThemes(new Theme { Id = 42, Name = "Erotic" })).Should().BeTrue();

        [Fact]
        public void EroticTheme_ByName_IsAdult() =>
            AdultContentRules.IsAdult(WithThemes(new Theme { Name = "erotic" })).Should().BeTrue();

        [Fact]
        public void EroticTheme_AsBareId_IsAdult() =>
            AdultContentRules.IsAdult(new IGDB.Models.Game { Themes = new IdentitiesOrValues<Theme>(new long[] { 1, 42 }) }).Should().BeTrue();

        [Fact]
        public void OtherThemes_AreNotAdult() =>
            AdultContentRules.IsAdult(WithThemes(new Theme { Id = 1, Name = "Action" }, new Theme { Id = 19, Name = "Horror" })).Should().BeFalse();

        [Fact]
        public void EsrbAdultsOnly_IsAdult() =>
            AdultContentRules.IsAdult(WithRatings("M", "AO")).Should().BeTrue();

        [Theory]
        [InlineData("18")]      // PEGI 18
        [InlineData("M")]       // ESRB Mature
        [InlineData("Z")]       // CERO Z
        [InlineData("R18+")]    // ACB
        public void ViolenceRatings_AreNotAdult(string rating) =>
            AdultContentRules.IsAdult(WithRatings(rating)).Should().BeFalse();

        [Fact]
        public void NoData_IsNotAdult() =>
            AdultContentRules.IsAdult(new IGDB.Models.Game()).Should().BeFalse();

        [Theory]
        [InlineData(new[] { 3 }, true)]          // Adult Only Sexual Content
        [InlineData(new[] { 1, 4 }, true)]       // Frequent Nudity or Sexual Content
        [InlineData(new[] { 1, 2, 5 }, false)]   // Cyberpunk 2077: some nudity, violence, mature
        [InlineData(new int[0], false)]
        public void SteamDescriptors(int[] ids, bool adult) =>
            AdultContentRules.IsAdult(ids).Should().Be(adult);

        [Fact]
        public void SteamDescriptors_Null_IsNotAdult() =>
            AdultContentRules.IsAdult((IEnumerable<int>?)null).Should().BeFalse();
    }
}
