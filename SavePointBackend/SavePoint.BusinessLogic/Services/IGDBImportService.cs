using IGDB;
using RestEase;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Games;
using SavePoint.Common.Enums;
using SavePoint.Common.Helpers;
using SavePoint.BusinessLogic.Services.Psn;
using SavePoint.Entities.Popularity;

namespace SavePoint.BusinessLogic.Services
{
	public class IGDBImportService : IIGDBImportService
	{
		private readonly IGDBClient _client;
		private readonly IGenreRepository _genreRepository;
		private readonly IGameRepository _gameRepository;
		private readonly ICompanyRepository _companyRepository;
		private readonly IPlatfromRepository _platformRepository;
		private readonly IPopularityRepository _popularityRepository;

		private const int BATCH_SIZE = 250;
		// IGDB allows 4 requests a second. A batch makes up to 4 requests (games + 3 popularity
		// types), so this pause keeps long runs from hitting the limit too often; WithRetry handles
		// the 429s that still happen.
		private const int DELAY_BETWEEN_BATCHES_MS = 1000;
		private const int MAX_RETRIES_ON_429 = 6;
		private static readonly int[] POPULARITY_TYPES = new int[] { 1, 2, 5 };
		private const string GAME_FIELDS =
			"id,name,summary,cover.*,first_release_date,total_rating,genres,platforms," +
			"involved_companies.company,involved_companies.developer,involved_companies.publisher," +
			"external_games.uid,external_games.external_game_source," + AdultContentRules.IgdbFields;

		/// <summary>IGDB's external_game_source id for Steam.</summary>
		private const int STEAM_SOURCE = 1;

		/// <summary>
		/// IGDB's external_game_source id for "PlayStation Store US" (the only PlayStation Store source in IGDB's
		/// documented external game sources). Its uids look like UP9000-CUSA00552_00-THELASTOFUS00000.
		/// </summary>
		private const int PLAYSTATION_STORE_SOURCE = 36;

		/// <summary>At most this many IGDB name searches per PlayStation job (one request each).</summary>
		private const int MAX_PSN_NAME_SEARCHES = 300;

		/// <summary>Genres, platforms and companies keyed by IGDB id, for linking imported games to them.</summary>
		private sealed record ReferenceData(
			IReadOnlyDictionary<long, Guid> GenreIds,
			IReadOnlyDictionary<long, Guid> PlatformIds,
			IReadOnlyDictionary<long, Guid> CompanyIds);

		/// <summary>
		/// Wraps an IGDB call with exponential backoff on HTTP 429 (Too Many Requests).
		/// Sleeps 2s, 4s, 8s, 16s, 32s, 60s before giving up. Pass maxRetries: 0 when a visitor is waiting.
		/// </summary>
		public static async Task<T> WithRetry<T>(Func<Task<T>> call, int maxRetries = MAX_RETRIES_ON_429)
		{
			for (int attempt = 0; ; attempt++)
			{
				try
				{
					return await call();
				}
				catch (ApiException ex) when ((int)ex.StatusCode == 429 && attempt < maxRetries)
				{
					var delaySec = Math.Min(60, (int)Math.Pow(2, attempt + 1));
					Console.WriteLine($"IGDB returned 429. Sleeping {delaySec}s before retry {attempt + 1}/{maxRetries}.");
					await Task.Delay(TimeSpan.FromSeconds(delaySec));
				}
			}
		}

		public IGDBImportService(IGDBClient client, IGenreRepository genreRepository, IGameRepository gameRepository, 
			ICompanyRepository companyRepository, IPlatfromRepository platfromRepository, IPopularityRepository popularityRepository)
		{
			_client = client;
			_genreRepository = genreRepository;
			_gameRepository = gameRepository;
			_companyRepository = companyRepository;
			_platformRepository = platfromRepository;
			_popularityRepository = popularityRepository;
		}

		/// <summary>
		/// Incremental import for all games with popularity data
		/// Checks existing games by update date, adds new games, and populates popularity
		/// </summary>
		public async Task ImportGamesIncrementalWithPopularityAsync(DateTime? lastUpdateDate = null)
		{
			var updateDate = lastUpdateDate ?? DateTime.UtcNow.AddDays(-7);
			var unixTimestamp = ((DateTimeOffset)updateDate).ToUnixTimeSeconds();

			Console.WriteLine($"Starting incremental games import with popularity for games updated after {updateDate}");

			var referenceData = await LoadReferenceDataAsync();
			_gameRepository.ClearTracking();

			int offset = 0;
			int totalGamesProcessed = 0;
			int newGamesAdded = 0;
			int existingGamesUpdated = 0;

			while (true)
			{
				Console.WriteLine($"Processing batch starting at offset {offset}...");

				// Games updated after the given date that pass the import filter
				var games = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					 IGDBClient.Endpoints.Games,
					 $"fields {GAME_FIELDS},updated_at; " +
					 $"where updated_at >= {unixTimestamp} & {IgdbGameFilter.Condition}; " +
					 $"sort updated_at asc; " +
					 $"limit {BATCH_SIZE}; offset {offset};"
				));

				if (games.Count() == 0)
				{
					Console.WriteLine("No more games to process");
					break;
				}

				// Extract external IDs from the batch
				var batchExternalIds = games
					.Where(g => g?.Id.HasValue == true)
					.Select(g => g!.Id!.Value)
					.ToList();

				// Batch check for existing games - SINGLE DATABASE CALL instead of multiple!
				var existingExternalIds = await _gameRepository.GetExistingExternalIdsAsync(batchExternalIds);

				Console.WriteLine($"Found {existingExternalIds.Count} existing games out of {batchExternalIds.Count} in this batch");

				// Process games and collect their IGDB ids for batch popularity import
				var savedExternalIds = new List<long>();

				foreach (var game in games)
				{
					if (game != null && game.Id.HasValue)
					{
						try
						{
							// Check if game already exists using the batch result
							bool isNewGame = !existingExternalIds.Contains(game.Id.Value);

							// Create or update game entity
							var gameEntity = CreateGameEntity(game, referenceData);
							await _gameRepository.InsertOrUpdateAsync(gameEntity);

							// Store for batch popularity import
							savedExternalIds.Add(game.Id.Value);

							if (isNewGame)
							{
								newGamesAdded++;
								Console.WriteLine($"Added new game: {game.Name}");
							}
							else
							{
								existingGamesUpdated++;
								Console.WriteLine($"Updated existing game: {game.Name}");
							}

							totalGamesProcessed++;
						}
						catch (Exception ex)
						{
							// Drop the failed game's pending changes so they don't break the next save.
							_gameRepository.ClearTracking();
							Console.WriteLine($"Error processing game {game.Name}: {ex.Message}");
						}
					}
				}

				// Batch import popularity for all games in this batch
				await ImportPopularityForGamesBatch(savedExternalIds);
				_gameRepository.ClearTracking();

				Console.WriteLine($"Processed batch of {games.Count()} games. Total: {totalGamesProcessed} (New: {newGamesAdded}, Updated: {existingGamesUpdated})");

				offset += BATCH_SIZE;
				await Task.Delay(DELAY_BETWEEN_BATCHES_MS);
			}

			Console.WriteLine($"Incremental games import completed! Total processed: {totalGamesProcessed}, New: {newGamesAdded}, Updated: {existingGamesUpdated}");
		}

		/// <summary>
		/// Incremental import for base data (genres, companies, platforms)
		/// Checks existing data by update date and adds new items
		/// </summary>
		public async Task ImportBaseDataIncrementalAsync(DateTime? lastUpdateDate = null)
		{
			var updateDate = lastUpdateDate ?? DateTime.UtcNow.AddDays(-7);
			var unixTimestamp = ((DateTimeOffset)updateDate).ToUnixTimeSeconds();

			Console.WriteLine($"Starting incremental base data import for data updated after {updateDate}");

			// Import genres incrementally
			await ImportGenresIncrementalAsync(unixTimestamp);
			
			// Import companies incrementally
			await ImportCompaniesIncrementalAsync(unixTimestamp);
			
			// Import platforms incrementally
			await ImportPlatformsIncrementalAsync(unixTimestamp);

			Console.WriteLine("Incremental base data import completed");
		}

		/// <summary>
		/// IGDB's total_rating combines critic and user scores on a 0–100 scale; SavePoint stores 0–10.
		/// 0 means "no rating" (the frontend shows N/A).
		/// </summary>
		public static double ToTenPointRating(double? igdbTotalRating) =>
			igdbTotalRating is > 0 ? Math.Round(igdbTotalRating.Value / 10.0, 1) : 0;

		public async Task<int> BackfillMissingRatingsAsync()
		{
			// IGDB accepts up to 500 ids per query.
			const int idsPerRequest = 500;

			var externalIds = await _gameRepository.GetExternalIdsWithoutRatingAsync();
			Console.WriteLine($"Rating backfill: {externalIds.Count} games have no rating");

			var totalUpdated = 0;
			foreach (var chunk in externalIds.Chunk(idsPerRequest))
			{
				var games = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					IGDBClient.Endpoints.Games,
					$"fields id,total_rating; where id = ({string.Join(",", chunk)}) & total_rating != null; limit {idsPerRequest};"
				));

				var ratings = games
					.Where(g => g?.Id != null)
					.Select(g => (Id: g.Id!.Value, Rating: ToTenPointRating(g.TotalRating)))
					.Where(x => x.Rating > 0)
					.ToDictionary(x => x.Id, x => x.Rating);

				if (ratings.Count > 0)
				{
					totalUpdated += await _gameRepository.SetRatingsByExternalIdAsync(ratings);
				}
			}

			Console.WriteLine($"Rating backfill: set ratings for {totalUpdated} games");
			return totalUpdated;
		}

		public async Task<int> BackfillAdultFlagsAsync()
		{
			// IGDB accepts up to 500 ids per query.
			const int idsPerRequest = 500;

			var externalIds = await _gameRepository.GetAllExternalIdsAsync();
			Console.WriteLine($"Adult flag backfill: checking {externalIds.Count} IGDB games");

			var adult = new List<long>();
			foreach (var chunk in externalIds.Order().Chunk(idsPerRequest))
			{
				var games = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					IGDBClient.Endpoints.Games,
					$"fields id,{AdultContentRules.IgdbFields}; where id = ({string.Join(",", chunk)}); limit {idsPerRequest};"
				));
				adult.AddRange(games.Where(g => g?.Id != null && AdultContentRules.IsAdult(g)).Select(g => g.Id!.Value));
				await Task.Delay(DELAY_BETWEEN_BATCHES_MS / 4);
			}

			var updated = await _gameRepository.SetAdultByExternalIdsAsync(adult);
			Console.WriteLine($"Adult flag backfill: {adult.Count} adult games on IGDB, {updated} newly flagged");
			return updated;
		}

		/// <summary>The game's Steam app id from its (expanded) external_games, if it has one.</summary>
		private static int? SteamAppIdOf(IGDB.Models.Game game) =>
			game.ExternalGames?.Values?
				.Where(e => e?.ExternalGameSource?.Id == STEAM_SOURCE)
				.Select(e => ParseAppId(e.Uid))
				.FirstOrDefault(id => id != null);

		private static int? ParseAppId(string? uid) =>
			int.TryParse(uid, out var id) && id > 0 ? id : null;

		/// <summary>
		/// Steam app id per IGDB game id, from IGDB's external_games. Pass either IGDB game ids or Steam uids.
		/// </summary>
		private async Task<Dictionary<long, int>> QuerySteamExternalGamesAsync(string condition, int limit)
		{
			var rows = await WithRetry(() => _client.QueryAsync<IGDB.Models.ExternalGame>(
				IGDBClient.Endpoints.ExternalGames,
				$"fields game,uid; where external_game_source = {STEAM_SOURCE} & {condition}; limit {limit};"
			));

			var result = new Dictionary<long, int>();
			foreach (var row in rows)
			{
				if (row?.Game?.Id is long gameId && ParseAppId(row.Uid) is int appId)
					result.TryAdd(gameId, appId);
			}
			return result;
		}

		public async Task<int> BackfillSteamAppIdsAsync()
		{
			const int idsPerRequest = 500;

			var externalIds = await _gameRepository.GetExternalIdsWithoutSteamAppIdAsync();
			Console.WriteLine($"Steam app id backfill: {externalIds.Count} games have none");

			var totalUpdated = 0;
			foreach (var chunk in externalIds.Chunk(idsPerRequest))
			{
				// A game can have a few Steam entries (editions, demos); 500 ids can return more than 500 rows.
				var appIds = await QuerySteamExternalGamesAsync($"game = ({string.Join(",", chunk)})", 500);
				if (appIds.Count > 0)
					totalUpdated += await _gameRepository.SetSteamAppIdsByExternalIdAsync(appIds);
				await Task.Delay(300);
			}

			Console.WriteLine($"Steam app id backfill: set app ids for {totalUpdated} games");
			return totalUpdated;
		}

		public async Task<int> LinkSteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds)
		{
			const int uidsPerRequest = 200;
			var totalUpdated = 0;
			foreach (var chunk in steamAppIds.Distinct().Chunk(uidsPerRequest))
			{
				var uids = string.Join(",", chunk.Select(id => $"\"{id}\""));
				var appIds = await QuerySteamExternalGamesAsync($"uid = ({uids})", 500);
				if (appIds.Count > 0)
					totalUpdated += await _gameRepository.SetSteamAppIdsByExternalIdAsync(appIds);
			}
			return totalUpdated;
		}

		/// <summary>
		/// PSN title ids per IGDB game id, from IGDB's external_games on the PlayStation Store source, read page by
		/// page (a game can have several store rows). Pass either IGDB game ids or store uids.
		/// </summary>
		private async Task<(Dictionary<long, IReadOnlyCollection<string>> TitleIds, int Rows)> QueryPsnExternalGamesAsync(string condition)
		{
			var result = await PsnStoreQuery.FetchAllAsync(async offset =>
			{
				var rows = await WithRetry(() => _client.QueryAsync<IGDB.Models.ExternalGame>(
					IGDBClient.Endpoints.ExternalGames,
					$"fields game,uid; where external_game_source = {PLAYSTATION_STORE_SOURCE} & {condition}; sort id asc; limit {PsnStoreQuery.PageSize}; offset {offset};"
				));
				return (IReadOnlyList<PsnStoreRow>)rows
					.Select(r => new PsnStoreRow(r?.Game?.Id, r?.Uid))
					.ToList();
			});
			if (result.CapHit)
				Console.WriteLine($"PSN title id lookup hit the {PsnStoreQuery.MaxPages}-page cap; some rows were not read");
			return (result.TitleIds, result.Rows);
		}

		public async Task<int> BackfillPsnTitleIdsAsync()
		{
			const int idsPerRequest = 200;

			var externalIds = await _gameRepository.GetExternalIdsWithoutPsnTitlesAsync();
			Console.WriteLine($"PSN title id backfill: {externalIds.Count} games have none");

			var totalAdded = 0;
			var gamesWithIds = 0;
			var totalRows = 0;
			foreach (var chunk in externalIds.Chunk(idsPerRequest))
			{
				var (titleIds, rows) = await QueryPsnExternalGamesAsync($"game = ({string.Join(",", chunk)})");
				totalRows += rows;
				gamesWithIds += titleIds.Count;
				if (titleIds.Count > 0)
					totalAdded += await _gameRepository.AddPsnTitleIdsByExternalIdAsync(titleIds);
				await Task.Delay(300);
			}

			Console.WriteLine($"PSN title id backfill: {gamesWithIds} games got title ids from {totalRows} IGDB rows ({totalAdded} title ids added)");
			return totalAdded;
		}

		public async Task<int> LinkPsnTitleIdsAsync(IReadOnlyCollection<string> titleIds)
		{
			var totalAdded = 0;
			foreach (var chunk in titleIds.Where(PsnNames.IsTitleId).Distinct().Chunk(100))
			{
				// Store uids embed the title id (UP9000-CUSA00552_00-...), so match on a substring.
				var condition = PsnStoreQuery.UidCondition(chunk);
				if (condition == null) continue;
				var (found, _) = await QueryPsnExternalGamesAsync(condition);
				if (found.Count > 0)
					totalAdded += await _gameRepository.AddPsnTitleIdsByExternalIdAsync(found);
			}
			return totalAdded;
		}

		public async Task<int> ImportGamesBySteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds)
		{
			const int uidsPerRequest = 200;
			// IGDB game id -> the Steam app id it was found by.
			var found = new Dictionary<long, int>();
			foreach (var chunk in steamAppIds.Distinct().Chunk(uidsPerRequest))
			{
				var uids = string.Join(",", chunk.Select(id => $"\"{id}\""));
				foreach (var (gameId, appId) in await QuerySteamExternalGamesAsync($"uid = ({uids})", 500))
					found.TryAdd(gameId, appId);
			}
			if (found.Count == 0)
				return 0;

			// Games already in the database only need the app id (the request-time lookup may have missed them).
			var existing = await _gameRepository.GetExistingExternalIdsAsync(found.Keys);
			var known = found.Where(kv => existing.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
			if (known.Count > 0)
				await _gameRepository.SetSteamAppIdsByExternalIdAsync(known);

			var missing = found.Keys.Where(id => !existing.Contains(id)).ToList();
			var added = await ImportOwnedIgdbGamesAsync(missing, (entity, externalId) => entity.SteamAppId = found[externalId]);

			Console.WriteLine($"Steam games import: {found.Count} found on IGDB, {added} new games added");
			return added;
		}

		/// <summary>
		/// Imports these IGDB games (none of them in the database yet). Someone owns them, so they come in without
		/// the mainstream filter the catalogue sync uses. <paramref name="decorate"/> can stamp store ids on each.
		/// Returns games added.
		/// </summary>
		private async Task<int> ImportOwnedIgdbGamesAsync(IReadOnlyCollection<long> missing, Action<Game, long>? decorate = null)
		{
			if (missing.Count == 0)
				return 0;

			var referenceData = await LoadReferenceDataAsync();
			_gameRepository.ClearTracking();

			var added = 0;
			foreach (var chunk in missing.Chunk(BATCH_SIZE))
			{
				var games = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					IGDBClient.Endpoints.Games,
					$"fields {GAME_FIELDS}; where id = ({string.Join(",", chunk)}); limit {BATCH_SIZE};"
				));

				var newGames = new List<Game>();
				foreach (var game in games)
				{
					if (game?.Id is not long externalId || string.IsNullOrWhiteSpace(game.Name))
						continue;
					try
					{
						var entity = CreateGameEntity(game, referenceData);
						decorate?.Invoke(entity, externalId);
						newGames.Add(entity);
					}
					catch (Exception ex)
					{
						Console.WriteLine($"Error processing game {game.Name} (IGDB {externalId}): {ex.Message}");
					}
				}

				var saved = await SaveNewGamesAsync(newGames);
				added += saved.Count;
				await ImportPopularityForGamesBatch(saved.Select(g => g.ExternalId!.Value).ToList());
				_gameRepository.ClearTracking();
			}
			return added;
		}

		public async Task<int> ImportGamesByPsnTitleIdsAsync(IReadOnlyCollection<string> titleIds)
		{
			var found = new Dictionary<long, IReadOnlyCollection<string>>();
			foreach (var chunk in titleIds.Where(PsnNames.IsTitleId).Distinct().Chunk(100))
			{
				var condition = PsnStoreQuery.UidCondition(chunk);
				if (condition == null) continue;
				var (rows, _) = await QueryPsnExternalGamesAsync(condition);
				foreach (var (gameId, ids) in rows)
					found[gameId] = found.TryGetValue(gameId, out var have) ? have.Union(ids).ToList() : ids;
			}
			if (found.Count == 0)
				return 0;

			var existing = await _gameRepository.GetExistingExternalIdsAsync(found.Keys);
			var added = await ImportOwnedIgdbGamesAsync(found.Keys.Where(id => !existing.Contains(id)).ToList());
			// Title ids go on known and new games alike: that is what the library is matched by.
			await _gameRepository.AddPsnTitleIdsByExternalIdAsync(found);

			Console.WriteLine($"PSN games import: {found.Count} found on IGDB by title id, {added} new games added");
			return added;
		}

		public async Task<int> ImportPsnGamesByNamesAsync(IReadOnlyCollection<string> names)
		{
			var found = new HashSet<long>();
			foreach (var name in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Take(MAX_PSN_NAME_SEARCHES))
			{
				var escaped = name.Replace("\\", " ").Replace("\"", " ");
				var candidates = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					IGDBClient.Endpoints.Games,
					$"search \"{escaped}\"; fields id,name; where platforms = ({PsnNameMatch.IgdbPlatformIds}); limit 20;"
				));
				if (PsnNameMatch.Pick(name, candidates.Where(c => c?.Id != null).Select(c => (c.Id!.Value, c.Name ?? string.Empty))) is long id)
					found.Add(id);
				await Task.Delay(300);
			}
			if (found.Count == 0)
				return 0;

			var existing = await _gameRepository.GetExistingExternalIdsAsync(found);
			var added = await ImportOwnedIgdbGamesAsync(found.Where(id => !existing.Contains(id)).ToList());
			Console.WriteLine($"PSN games import: {found.Count} found on IGDB by name, {added} new games added");
			return added;
		}

		public async Task<Guid?> ImportOnDemandGameAsync(long igdbId)
		{
			var known = await _gameRepository.GetIdsByExternalIdsAsync(new[] { igdbId });
			if (known.TryGetValue(igdbId, out var existingId))
				return existingId;

			// A visitor is waiting: one attempt, no WithRetry backoff.
			var games = await _client.QueryAsync<IGDB.Models.Game>(
				IGDBClient.Endpoints.Games,
				$"fields {GAME_FIELDS}; where id = {igdbId} & {IgdbGameFilter.OnDemandCondition}; limit 1;");
			var game = games.FirstOrDefault(g => g?.Id == igdbId && !string.IsNullOrWhiteSpace(g.Name));
			if (game == null)
				return null;

			var entity = CreateGameEntity(game, await LoadReferenceDataForAsync(game));
			var id = await _gameRepository.AddOrGetAsync(entity);
			// No backoff here either: the visitor holds one of the few site-wide IGDB slots.
			await ImportPopularityForGamesBatch(new[] { igdbId }, maxRetries: 0);
			_gameRepository.ClearTracking();
			return id;
		}

		/// <summary>
		/// Genres, platforms and companies for one game only: loading all of them (tens of thousands of
		/// companies) is fine for a sync job but too heavy for a visitor's request.
		/// </summary>
		private async Task<ReferenceData> LoadReferenceDataForAsync(IGDB.Models.Game game)
		{
			var genreIds = game.Genres?.Ids ?? Array.Empty<long>();
			var platformIds = game.Platforms?.Ids ?? Array.Empty<long>();
			var companyIds = (game.InvolvedCompanies?.Values ?? Array.Empty<IGDB.Models.InvolvedCompany>())
				.Select(c => c.Company?.Id)
				.OfType<long>()
				.ToList();

			var genres = genreIds.Length == 0 ? new List<Genre>() : await _genreRepository.GetByExternalIds(genreIds);
			var platforms = platformIds.Length == 0 ? new List<Platform>() : await _platformRepository.GetByExternalIds(platformIds);
			var companies = companyIds.Count == 0 ? new List<Company>() : await _companyRepository.GetByExternalIds(companyIds);

			return new ReferenceData(
				genres.Where(g => g.ExternalId.HasValue).ToDictionary(g => g.ExternalId!.Value, g => g.Id),
				platforms.Where(p => p.ExternalId.HasValue).ToDictionary(p => p.ExternalId!.Value, p => p.Id),
				companies.Where(c => c.ExternalId.HasValue).ToDictionary(c => c.ExternalId!.Value, c => c.Id));
		}

		/// <summary>
		/// Full sync: imports every game that matches <see cref="IgdbGameFilter"/> and is not in the database yet.
		/// Games already in the database are skipped, so a stopped run can simply be started again.
		/// Memory stays flat: only the IGDB ids of existing games are kept, and each batch is saved
		/// with one database call and then forgotten.
		/// </summary>
		public async Task ImportAllGamesFullSyncAsync()
		{
			Console.WriteLine("Starting full database sync - importing all matching games not in database");

			var referenceData = await LoadReferenceDataAsync();
			var existingExternalIds = await _gameRepository.GetAllExternalIdsAsync();
			// The reference lists are only read from here on; stop tracking them.
			_gameRepository.ClearTracking();

			var condition = IgdbGameFilter.Condition;
			var matching = await WithRetry(() => _client.CountAsync(IGDBClient.Endpoints.Games, $"where {condition};"));
			Console.WriteLine($"{matching.Count} games on IGDB match the import filter; {existingExternalIds.Count} games already in database");

			int offset = 0;
			int newGamesAdded = 0;
			int skippedExistingGames = 0;
			int failedGames = 0;

			while (true)
			{
				var games = await WithRetry(() => _client.QueryAsync<IGDB.Models.Game>(
					 IGDBClient.Endpoints.Games,
					 $"fields {GAME_FIELDS}; " +
					 $"where {condition}; " +
					 $"sort id asc; " +
					 $"limit {BATCH_SIZE}; offset {offset};"
				));

				if (games.Length == 0)
				{
					Console.WriteLine("No more games to process");
					break;
				}

				var newGames = new List<Game>();
				foreach (var game in games)
				{
					if (game?.Id is not long externalId)
						continue;

					if (!existingExternalIds.Add(externalId))
					{
						skippedExistingGames++;
						continue;
					}

					try
					{
						newGames.Add(CreateGameEntity(game, referenceData));
					}
					catch (Exception ex)
					{
						failedGames++;
						Console.WriteLine($"Error processing game {game.Name} (IGDB {externalId}): {ex.Message}");
					}
				}

				var saved = await SaveNewGamesAsync(newGames);
				newGamesAdded += saved.Count;
				failedGames += newGames.Count - saved.Count;

				await ImportPopularityForGamesBatch(saved.Select(g => g.ExternalId!.Value).ToList());
				_gameRepository.ClearTracking();

				offset += games.Length;
				Console.WriteLine($"Full sync: {offset}/{matching.Count} checked. New: {newGamesAdded}, Skipped existing: {skippedExistingGames}, Failed: {failedGames}");

				await Task.Delay(DELAY_BETWEEN_BATCHES_MS);
			}

			Console.WriteLine($"Full database sync completed! New games added: {newGamesAdded}, Skipped existing: {skippedExistingGames}, Failed: {failedGames}");
		}

		/// <summary>
		/// Saves a batch of new games with one database call. If that fails (one bad row fails the whole
		/// batch), saves them one at a time so a single bad game does not lose the other 249.
		/// Returns the games that were saved.
		/// </summary>
		private async Task<List<Game>> SaveNewGamesAsync(List<Game> games)
		{
			if (games.Count == 0)
				return games;

			try
			{
				await _gameRepository.AddRangeAsync(games);
				return games;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"Saving a batch of {games.Count} games failed ({ex.Message}); saving them one at a time.");
				_gameRepository.ClearTracking();
			}

			var saved = new List<Game>();
			foreach (var game in games)
			{
				try
				{
					await _gameRepository.AddRangeAsync(new[] { game });
					saved.Add(game);
				}
				catch (Exception ex)
				{
					_gameRepository.ClearTracking();
					Console.WriteLine($"Could not save game {game.Name} (IGDB {game.ExternalId}): {ex.Message}");
				}
			}
			return saved;
		}

		// Helper methods

		private async Task ImportGenresIncrementalAsync(long unixTimestamp)
		{
			Console.WriteLine("Starting incremental genres import...");

			int offset = 0;
			int totalProcessed = 0;
			bool hasMore = true;

			while (hasMore)
			{
				var response = await WithRetry(() => _client.QueryAsync<IGDB.Models.Genre>(
					IGDBClient.Endpoints.Genres,
					$"fields id,name,updated_at; where updated_at >= {unixTimestamp}; limit {BATCH_SIZE}; offset {offset};"
				));

				if (response.Count() == 0)
				{
					hasMore = false;
					break;
				}

				foreach (var g in response)
				{
					try
					{
						var genre = new Genre
						{
							Id = Guid.NewGuid(),
							ExternalId = g.Id,
							Name = g.Name,
							CreatedAt = DateTime.UtcNow,
							UpdatedAt = DateTime.UtcNow
						};
						await _genreRepository.InsertOrUpdateAsync(genre);
						totalProcessed++;
					}
					catch (Exception ex)
					{
						Console.WriteLine($"Error processing genre {g.Name}: {ex.Message}");
					}
				}

				Console.WriteLine($"Processed {response.Count()} genres");
				offset += BATCH_SIZE;
				await Task.Delay(DELAY_BETWEEN_BATCHES_MS);
			}

			Console.WriteLine($"Incremental genres import completed. Total processed: {totalProcessed}");
		}

		private async Task ImportCompaniesIncrementalAsync(long unixTimestamp)
		{
			Console.WriteLine("Starting incremental companies import...");

			int offset = 0;
			bool hasMore = true;
			var companyBatch = new List<Company>();

			while (hasMore)
			{
				var result = await WithRetry(() => _client.QueryAsync<IGDB.Models.Company>(
					IGDBClient.Endpoints.Companies,
					$"fields id,name,description,logo.*,updated_at; where updated_at >= {unixTimestamp}; limit {BATCH_SIZE}; offset {offset};"
				));

				if (result.Count() == 0)
				{
					hasMore = false;
					break;
				}

				foreach (var c in result)
				{
					var company = new Company
					{
						Id = Guid.NewGuid(),
						ExternalId = c.Id,
						Name = c.Name,
					};
					companyBatch.Add(company);
				}

				if (companyBatch.Any())
				{
					await _companyRepository.InsertOrUpdateAsyncBatch(companyBatch);
					Console.WriteLine($"Processed {companyBatch.Count} companies");
					companyBatch.Clear();
				}

				offset += BATCH_SIZE;
				await Task.Delay(DELAY_BETWEEN_BATCHES_MS);
			}

			Console.WriteLine("Incremental companies import completed");
		}

		private async Task ImportPlatformsIncrementalAsync(long unixTimestamp)
		{
			Console.WriteLine("Starting incremental platforms import...");

			int offset = 0;
			bool hasMore = true;
			var platformBatch = new List<Platform>();

			while (hasMore)
			{
				var result = await WithRetry(() => _client.QueryAsync<IGDB.Models.Platform>(
					IGDBClient.Endpoints.Platforms,
					$"fields id,name,abbreviation,updated_at; where updated_at >= {unixTimestamp}; limit {BATCH_SIZE}; offset {offset};"
				));

				if (result.Count() == 0)
				{
					hasMore = false;
					break;
				}

				foreach (var p in result)
				{
					var platform = new Platform
					{
						Id = Guid.NewGuid(),
						ExternalId = p.Id,
						Name = p.Name,
						Abbreviation = p.Abbreviation
					};
					platformBatch.Add(platform);
				}

				if (platformBatch.Any())
				{
					await _platformRepository.InsertOrUpdateAsyncBatch(platformBatch);
					Console.WriteLine($"Processed {platformBatch.Count} platforms");
					platformBatch.Clear();
				}

				offset += BATCH_SIZE;
				await Task.Delay(DELAY_BETWEEN_BATCHES_MS);
			}

			Console.WriteLine("Incremental platforms import completed");
		}

		/// <summary>
		/// Imports popularity scores for the games with the given IGDB ids. The games must already be saved;
		/// their internal ids are looked up by IGDB id, so this works for new and updated games alike.
		/// </summary>
		private async Task ImportPopularityForGamesBatch(IReadOnlyCollection<long> externalGameIds, int maxRetries = MAX_RETRIES_ON_429)
		{
			if (externalGameIds.Count == 0) return;

			try
			{
				var gameIdMap = await _gameRepository.GetIdsByExternalIdsAsync(externalGameIds);
				if (gameIdMap.Count == 0) return;

				var gameIdString = string.Join(",", gameIdMap.Keys);

				Console.WriteLine($"Importing popularity for {gameIdMap.Count} games...");

				var allPopularityData = new List<Popularity>();

				// Fetch popularity for all games in batch for each popularity type
				foreach (var popularityType in POPULARITY_TYPES)
				{
					try
					{
						// IGDB returns only 10 rows unless a limit is given; one row per game is at most BATCH_SIZE.
						var popularityResult = await WithRetry(() => _client.QueryAsync<IGDB.Models.PopularityPrimitive>(
							IGDBClient.Endpoints.PopularityPrimitives,
							$"fields game_id,value,popularity_type; where game_id = ({gameIdString}) & popularity_type = {popularityType}; limit 500;"
						), maxRetries);

						foreach (var p in popularityResult)
						{
							if (p.GameId.HasValue && gameIdMap.TryGetValue(p.GameId.Value, out var internalGameId))
							{
								var popularity = new Popularity
								{
									Id = Guid.NewGuid(),
									ExternalGameId = p.GameId.Value,
									GameId = internalGameId,
									PopularityScore = (decimal)(p.Value ?? 0),
									PopularityType = p.PopularityType?.Id ?? popularityType,
									CreatedAt = DateTime.UtcNow,
									UpdatedAt = DateTime.UtcNow
								};
								allPopularityData.Add(popularity);
							}
						}
					}
					catch (Exception ex)
					{
						Console.WriteLine($"Error fetching popularity type {popularityType}: {ex.Message}");
					}
				}

				// Save all popularity data in one batch
				if (allPopularityData.Any())
				{
					await _popularityRepository.InsertOrUpdateAsyncBatch(allPopularityData);
					Console.WriteLine($"Imported {allPopularityData.Count} popularity records");
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine($"Error in batch popularity import: {ex.Message}");
			}
		}

		/// <summary>Loads genres, platforms and companies once, keyed by IGDB id.</summary>
		private async Task<ReferenceData> LoadReferenceDataAsync()
		{
			var genres = await _genreRepository.GetAllAsync();
			var platforms = await _platformRepository.GetAllAsync();
			var companies = await _companyRepository.GetAllAsync();

			return new ReferenceData(
				genres.Where(g => g.ExternalId.HasValue).ToDictionary(g => g.ExternalId!.Value, g => g.Id),
				platforms.Where(p => p.ExternalId.HasValue).ToDictionary(p => p.ExternalId!.Value, p => p.Id),
				companies.Where(c => c.ExternalId.HasValue).ToDictionary(c => c.ExternalId!.Value, c => c.Id));
		}

		private static Game CreateGameEntity(IGDB.Models.Game game, ReferenceData referenceData)
		{
			// IGDB hands back a 90x90 thumbnail URL; ask for the full-size cover instead.
			var coverUrl = IgdbImageUrl.ToCoverUrl(game.Cover?.Value?.Url);

			// Map IGDB genre IDs to internal GUIDs
			var gameGenres = (game.Genres?.Ids ?? Array.Empty<long>())
				.Distinct()
				.Where(referenceData.GenreIds.ContainsKey)
				.Select(id => new GameGenre { Id = Guid.NewGuid(), GenreId = referenceData.GenreIds[id] })
				.ToList();

			// Map IGDB platform IDs to internal GUIDs
			var gamePlatforms = (game.Platforms?.Ids ?? Array.Empty<long>())
				.Distinct()
				.Where(referenceData.PlatformIds.ContainsKey)
				.Select(id => new GamePlatform { Id = Guid.NewGuid(), PlatformId = referenceData.PlatformIds[id] })
				.ToList();

			// Map IGDB company relationships; a company can be both developer and publisher.
			var companyRoles = new HashSet<(Guid CompanyId, CompanyRole Role)>();
			foreach (var involvedCompany in game.InvolvedCompanies?.Values ?? Array.Empty<IGDB.Models.InvolvedCompany>())
			{
				if (involvedCompany.Company?.Id is not long companyExternalId
					|| !referenceData.CompanyIds.TryGetValue(companyExternalId, out var companyId))
					continue;

				if (involvedCompany.Developer == true)
					companyRoles.Add((companyId, CompanyRole.Developer));
				if (involvedCompany.Publisher == true)
					companyRoles.Add((companyId, CompanyRole.Publisher));
			}
			var gameCompanies = companyRoles
				.Select(r => new GameCompany { Id = Guid.NewGuid(), CompanyId = r.CompanyId, Role = r.Role })
				.ToList();

			//create game entity
			var gameEntity = new Game
			{
				Id = Guid.NewGuid(),
				ExternalId = game.Id,
				Name = game.Name,
				Summary = game.Summary,
				CoverUrl = coverUrl,
				Rating = ToTenPointRating(game.TotalRating),
				ReleaseDate = game.FirstReleaseDate?.UtcDateTime ?? DateTime.MinValue,
				SteamAppId = SteamAppIdOf(game),
				IsAdult = AdultContentRules.IsAdult(game),
				CreatedAt = DateTime.UtcNow,
				UpdatedAt = DateTime.UtcNow,
				GameGenres = gameGenres,
				GamePlatforms = gamePlatforms,
				GameCompanies = gameCompanies
			};

			// Set the GameId for all related entities
			gameGenres.ForEach(gg => gg.GameId = gameEntity.Id);
			gamePlatforms.ForEach(gp => gp.GameId = gameEntity.Id);
			gameCompanies.ForEach(gc => gc.GameId = gameEntity.Id);

			return gameEntity;
		}
	}
}
