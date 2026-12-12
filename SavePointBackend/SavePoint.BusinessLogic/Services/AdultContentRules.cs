namespace SavePoint.BusinessLogic.Services
{
	/// <summary>
	/// Decides whether a game is adult (sexual) content, from IGDB and Steam store data.
	/// Only sexual content counts: games rated 18+ for violence alone (PEGI 18, ESRB M, CERO Z, USK 18) are not adult.
	/// </summary>
	public static class AdultContentRules
	{
		/// <summary>IGDB theme id for "Erotic".</summary>
		public const long IgdbEroticThemeId = 42;

		public const string IgdbEroticThemeName = "Erotic";

		/// <summary>ESRB "Adults Only" as IGDB's age rating category names it.</summary>
		public const string EsrbAdultsOnlyRating = "AO";

		/// <summary>
		/// Steam store content descriptor ids that mean adult content:
		/// 3 Adult Only Sexual Content, 4 Frequent Nudity or Sexual Content.
		/// Not counted: 1 Some Nudity or Sexual Content, 2 Frequent Violence or Gore, 5 General Mature Content.
		/// </summary>
		public static readonly int[] SteamAdultDescriptorIds = { 3, 4 };

		/// <summary>The IGDB fields IsAdult(IGDB.Models.Game) reads, for a query's "fields" list.</summary>
		public const string IgdbFields = "themes.name,age_ratings.rating_category.rating";

		/// <summary>True if the IGDB game has the "Erotic" theme or an ESRB AO rating (needs <see cref="IgdbFields"/>).</summary>
		public static bool IsAdult(IGDB.Models.Game game)
		{
			var themeIds = game.Themes?.Ids ?? Array.Empty<long>();
			var themes = game.Themes?.Values ?? Array.Empty<IGDB.Models.Theme>();
			if (themeIds.Contains(IgdbEroticThemeId)
				|| themes.Any(t => t.Id == IgdbEroticThemeId || string.Equals(t.Name, IgdbEroticThemeName, StringComparison.OrdinalIgnoreCase)))
				return true;

			var ratings = game.AgeRatings?.Values ?? Array.Empty<IGDB.Models.AgeRating>();
			return ratings.Any(r => string.Equals(r.RatingCategory?.Value?.Rating, EsrbAdultsOnlyRating, StringComparison.OrdinalIgnoreCase));
		}

		/// <summary>True if Steam's content descriptors mark the app as adult.</summary>
		public static bool IsAdult(IEnumerable<int>? steamContentDescriptorIds) =>
			steamContentDescriptorIds?.Any(id => SteamAdultDescriptorIds.Contains(id)) == true;
	}
}
