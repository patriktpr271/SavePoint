using FluentAssertions;
using SavePoint.BusinessLogic.Services;
using Xunit;

namespace SavePoint.Tests.Services
{
	public class IgdbRatingConversionTests
	{
		[Theory]
		[InlineData(95.47, 9.5)]
		[InlineData(72.0, 7.2)]
		[InlineData(100.0, 10.0)]
		public void ToTenPointRating_ConvertsIgdbScale(double igdb, double expected)
		{
			IGDBImportService.ToTenPointRating(igdb).Should().Be(expected);
		}

		[Theory]
		[InlineData(null)]
		[InlineData(0.0)]
		public void ToTenPointRating_ReturnsZeroWhenUnrated(double? igdb)
		{
			IGDBImportService.ToTenPointRating(igdb).Should().Be(0);
		}
	}
}
