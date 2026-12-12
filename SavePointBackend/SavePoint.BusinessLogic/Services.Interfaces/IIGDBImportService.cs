using SavePoint.Entities.Games;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SavePoint.BusinessLogic.Services.Interfaces
{
	public interface IIGDBImportService
	{
		/// <summary>
		/// Incremental import for all games with popularity data
		/// Checks existing games by update date, adds new games, and populates popularity
		/// </summary>
		/// <param name="lastUpdateDate">Only import games updated after this date. If null, defaults to 7 days ago.</param>
		Task ImportGamesIncrementalWithPopularityAsync(DateTime? lastUpdateDate = null);
		
		/// <summary>
		/// Incremental import for base data (genres, companies, platforms)
		/// Checks existing data by update date and adds new items
		/// </summary>
		/// <param name="lastUpdateDate">Only import data updated after this date. If null, defaults to 7 days ago.</param>
		Task ImportBaseDataIncrementalAsync(DateTime? lastUpdateDate = null);

		/// <summary>
		/// One-time full database sync - imports all games that don't exist in database
		/// Does not use date filtering, only checks by external game ID
		/// </summary>
		Task ImportAllGamesFullSyncAsync();

		/// <summary>
		/// Fills in Rating for games imported before ratings were requested from IGDB.
		/// Returns the number of games that got a rating.
		/// </summary>
		Task<int> BackfillMissingRatingsAsync();

		/// <summary>
		/// Fills in SteamAppId for games that don't have one, from IGDB's external games.
		/// Returns the number of games that got an app id.
		/// </summary>
		Task<int> BackfillSteamAppIdsAsync();

		/// <summary>
		/// Sets IsAdult on games whose IGDB data marks them adult (theme "Erotic" or ESRB AO). Never clears the flag.
		/// Returns the number of games newly flagged.
		/// </summary>
		Task<int> BackfillAdultFlagsAsync();

		/// <summary>
		/// Looks up the given Steam app ids on IGDB and stores them on the matching games in the database.
		/// Used by the Steam library import for games the backfill hasn't reached. Returns rows updated.
		/// </summary>
		Task<int> LinkSteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds);

		/// <summary>
		/// Imports the IGDB games behind these Steam app ids that aren't in the database yet, without the
		/// mainstream filter (someone owns them), and stores the app id on ones that are. Returns games added.
		/// </summary>
		Task<int> ImportGamesBySteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds);

		/// <summary>
		/// Stores PSN title ids on games that have none, from IGDB's PlayStation Store external games.
		/// Returns the number of title ids added.
		/// </summary>
		Task<int> BackfillPsnTitleIdsAsync();

		/// <summary>
		/// Looks up the given PSN title ids on IGDB and stores them on the matching games in the database.
		/// Used by the PlayStation library import for games the backfill hasn't reached. Returns title ids added.
		/// </summary>
		Task<int> LinkPsnTitleIdsAsync(IReadOnlyCollection<string> titleIds);

		/// <summary>
		/// Imports the IGDB games behind these PSN title ids that aren't in the database yet (no mainstream
		/// filter: someone owns them), and stores the title ids on known and new games. Returns games added.
		/// </summary>
		Task<int> ImportGamesByPsnTitleIdsAsync(IReadOnlyCollection<string> titleIds);

		/// <summary>
		/// For PSN titles IGDB has no store row for: searches IGDB's PlayStation games by each name and imports
		/// the one whose normalised name matches exactly (skipped when none or several do). Returns games added.
		/// </summary>
		Task<int> ImportPsnGamesByNamesAsync(IReadOnlyCollection<string> names);

		/// <summary>
		/// Imports one game a visitor picked from an IGDB search, if it passes IgdbGameFilter.OnDemandCondition.
		/// Returns its SavePoint id (existing or new), or null if IGDB has no such game. One IGDB attempt, no retries.
		/// </summary>
		Task<Guid?> ImportOnDemandGameAsync(long igdbId);
	}
}
