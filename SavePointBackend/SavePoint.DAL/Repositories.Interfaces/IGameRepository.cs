using SavePoint.Entities.Common;
using SavePoint.Entities.Games;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SavePoint.DAL.Repositories.Interfaces
{
	public interface IGameRepository
	{
		Task InsertOrUpdateAsync(Game game);
		Task<Game?> GetByExternalIdAsync(long? externalId);
		Task<Game?> GetByIdWithDetailsAsync(Guid id);
		Task<List<Game>> GetAllAsync();
		Task<PagedResult<Game>> GetGames(
			int pageNumber = 1, 
			int pageSize = 20,
			string? search = null,
			string? sortBy = null,
			string? sortOrder = "asc",
			double? minRating = null,
			double? maxRating = null,
			int? fromYear = null,
			int? toYear = null,
			Guid[]? platformIds = null, // Changed to Guid array for IDs
			Guid[]? companyIds = null, // Changed to Guid array for IDs
			Guid[]? genreIds = null, // Changed to Guid array for IDs
			bool includeAdult = false); // Adult games (Game.IsAdult) only for viewers who opted in
		Task<PagedResult<Game>> GetPopularGames(int popularityType, int pageNumber = 1, int pageSize = 20, bool includeAdult = false);
		
		// Add batch method for checking existing games
		Task<HashSet<long>> GetExistingExternalIdsAsync(IEnumerable<long> externalIds);

		/// <summary>IGDB ids of every game in the database. Reads only the ids, without tracking.</summary>
		Task<HashSet<long>> GetAllExternalIdsAsync();

		/// <summary>Internal ids of the games with the given IGDB ids, keyed by IGDB id. Missing games are left out.</summary>
		Task<Dictionary<long, Guid>> GetIdsByExternalIdsAsync(IEnumerable<long> externalIds);

		/// <summary>Inserts new games (with their genre, platform and company links) in one save, then stops tracking them.</summary>
		Task AddRangeAsync(IReadOnlyCollection<Game> games);

		/// <summary>
		/// Saves one new game (ExternalId set) like <see cref="AddRangeAsync"/> and returns the SavePoint id it ends up
		/// under. If a game with the same IGDB id was saved meanwhile (the unique index rejects this one), returns that
		/// game's id instead. Other failures are rethrown.
		/// </summary>
		Task<Guid> AddOrGetAsync(Game game);

		/// <summary>Stops tracking everything loaded so far, so a long import does not keep it all in memory.</summary>
		void ClearTracking();

		/// <summary>Sets IsAdult on the games with the given IGDB ids. Returns the number of games newly flagged.</summary>
		Task<int> SetAdultByExternalIdsAsync(IReadOnlyCollection<long> externalIds);

		/// <summary>Steam app ids of games created from Steam's store data (no IGDB id).</summary>
		Task<List<int>> GetSteamOnlyAppIdsAsync();

		/// <summary>Sets IsAdult on games with the given Steam app ids. Returns the number of games newly flagged.</summary>
		Task<int> SetAdultBySteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds);

		/// <summary>IGDB ids of all games that have no rating stored yet (Rating == 0).</summary>
		Task<List<long>> GetExternalIdsWithoutRatingAsync();

		/// <summary>Sets Rating for the games with the given IGDB ids. Returns the number of rows updated.</summary>
		Task<int> SetRatingsByExternalIdAsync(IReadOnlyDictionary<long, double> ratingsByExternalId);

		/// <summary>IGDB ids of all games that have no Steam app id stored yet.</summary>
		Task<List<long>> GetExternalIdsWithoutSteamAppIdAsync();

		/// <summary>Sets SteamAppId for the games with the given IGDB ids. Returns the number of rows updated.</summary>
		Task<int> SetSteamAppIdsByExternalIdAsync(IReadOnlyDictionary<long, int> steamAppIdsByExternalId);

		/// <summary>Internal ids of games with any of the given Steam app ids, keyed by app id (first match wins).</summary>
		Task<Dictionary<int, Guid>> GetIdsBySteamAppIdsAsync(IEnumerable<int> steamAppIds);

		/// <summary>IGDB ids of all games that have no PSN title ids stored yet.</summary>
		Task<List<long>> GetExternalIdsWithoutPsnTitlesAsync();

		/// <summary>Adds PSN title ids to the games with the given IGDB ids, skipping ones already stored. Returns the number of title ids added.</summary>
		Task<int> AddPsnTitleIdsByExternalIdAsync(IReadOnlyDictionary<long, IReadOnlyCollection<string>> titleIdsByExternalId);

		/// <summary>Internal ids of games with any of the given PSN title ids, keyed by title id (first match wins).</summary>
		Task<Dictionary<string, Guid>> GetIdsByPsnTitleIdsAsync(IEnumerable<string> titleIds);

		/// <summary>
		/// Internal ids of PlayStation games (a platform named PlayStation* or PS Vita) keyed by PsnNames.Normalise(name),
		/// for the given normalised names. A name shared by several such games is left out.
		/// </summary>
		Task<Dictionary<string, Guid>> GetPlayStationIdsByNormalisedNameAsync(IEnumerable<string> normalisedNames);
	}
}
