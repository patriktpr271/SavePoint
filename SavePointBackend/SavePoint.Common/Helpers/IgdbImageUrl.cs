using System.Text.RegularExpressions;

namespace SavePoint.Common.Helpers
{
	/// <summary>
	/// IGDB returns image URLs like "//images.igdb.com/igdb/image/upload/t_thumb/co1wyy.jpg".
	/// The size token (t_thumb = 90x90) is part of the path, so the same image can be requested
	/// at any size by swapping it. See https://api-docs.igdb.com/#images.
	/// </summary>
	public static class IgdbImageUrl
	{
		/// <summary>528x748: sharp on high-DPI screens at the sizes the frontend shows covers.</summary>
		public const string CoverSize = "t_cover_big_2x";

		/// <summary>180x256: for small covers in lists, such as IGDB search results.</summary>
		public const string SmallCoverSize = "t_cover_small_2x";

		private static readonly Regex SizeToken = new(@"/t_[a-z0-9_]+/", RegexOptions.Compiled | RegexOptions.IgnoreCase);

		/// <summary>
		/// Normalises an IGDB cover URL: requests <see cref="CoverSize"/> and makes the URL absolute (https).
		/// Non-IGDB, null and empty values are returned unchanged.
		/// </summary>
		public static string? ToCoverUrl(string? url) => ToCoverUrl(url, CoverSize);

		/// <summary>Like <see cref="ToCoverUrl(string?)"/>, at the given IGDB size token (such as <see cref="SmallCoverSize"/>).</summary>
		public static string? ToCoverUrl(string? url, string size)
		{
			if (string.IsNullOrWhiteSpace(url) || !url.Contains("images.igdb.com", StringComparison.OrdinalIgnoreCase))
			{
				return url;
			}

			var result = SizeToken.Replace(url, $"/{size}/", 1);
			return result.StartsWith("//") ? "https:" + result : result;
		}
	}
}
