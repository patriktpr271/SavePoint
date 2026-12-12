using FluentAssertions;
using SavePoint.Common.Helpers;
using Xunit;

namespace SavePoint.Tests.Helpers
{
	public class IgdbImageUrlTests
	{
		[Fact]
		public void ToCoverUrl_UpgradesThumbnailAndMakesUrlAbsolute()
		{
			var result = IgdbImageUrl.ToCoverUrl("//images.igdb.com/igdb/image/upload/t_thumb/co1wyy.jpg");

			result.Should().Be("https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co1wyy.jpg");
		}

		[Theory]
		[InlineData("https://images.igdb.com/igdb/image/upload/t_cover_small/co1wyy.jpg")]
		[InlineData("https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co1wyy.jpg")]
		public void ToCoverUrl_NormalisesAnySizeToken(string input)
		{
			IgdbImageUrl.ToCoverUrl(input)
				.Should().Be("https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co1wyy.jpg");
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		[InlineData("https://example.com/t_thumb/cover.jpg")]
		public void ToCoverUrl_LeavesNonIgdbValuesUnchanged(string? input)
		{
			IgdbImageUrl.ToCoverUrl(input).Should().Be(input);
		}
	
		[Fact]
		public void ToCoverUrl_WithSize_SwapsTheSizeToken()
		{
			IgdbImageUrl.ToCoverUrl("//images.igdb.com/igdb/image/upload/t_thumb/co1.jpg", IgdbImageUrl.SmallCoverSize)
				.Should().Be("https://images.igdb.com/igdb/image/upload/t_cover_small_2x/co1.jpg");
		}
	}
}
