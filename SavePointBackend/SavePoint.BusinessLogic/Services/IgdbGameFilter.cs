namespace SavePoint.BusinessLogic.Services
{
	/// <summary>
	/// Decides which IGDB games SavePoint imports: full, stand-alone games that people actually
	/// play and rate. IGDB's games list also holds DLCs, bundles, mods, episodes, ports and
	/// re-releases, and many entries nobody has rated or that have no cover.
	/// </summary>
	public static class IgdbGameFilter
	{
		/// <summary>
		/// IGDB game_type ids that count as a game of their own:
		/// 0 main game, 4 standalone expansion, 8 remake, 9 remaster, 10 expanded game.
		/// Left out: 1 DLC, 2 expansion, 3 bundle, 5 mod, 6 episode, 7 season, 11 port,
		/// 12 fork, 13 pack, 14 update.
		/// </summary>
		public static readonly int[] IncludedGameTypes = { 0, 4, 8, 9, 10 };

		/// <summary>
		/// Released games need at least this many ratings on IGDB (user and critic ratings together):
		/// at least one person rated it. Most full games on IGDB (about 240,000 in 2026-12) have none.
		/// Raise it for a smaller catalogue.
		/// </summary>
		public const int MinRatingCount = 1;

		/// <summary>
		/// Upcoming games have no ratings yet, so they are let in by hype instead: the number of
		/// people who follow the game on IGDB before release: at least one person follows it.
		/// </summary>
		public const int MinHypes = 1;

		/// <summary>
		/// The condition for games a visitor picks from an IGDB search: a game of its own, not an edition.
		/// No cover or rating needed, since someone asked for it by name. Same form as <see cref="Condition"/>.
		/// </summary>
		public static string OnDemandCondition =>
			$"game_type = ({string.Join(",", IncludedGameTypes)}) & version_parent = null";

		/// <summary>
		/// The condition for an IGDB "where" clause (without the "where" keyword and the closing ";").
		/// version_parent = null leaves out editions such as "Deluxe Edition" or "GOTY Edition",
		/// which IGDB stores as versions of the main game.
		/// </summary>
		public static string Condition =>
			$"{OnDemandCondition} & " +
			"cover != null & " +
			$"(total_rating_count >= {MinRatingCount} | hypes >= {MinHypes})";
	}
}
