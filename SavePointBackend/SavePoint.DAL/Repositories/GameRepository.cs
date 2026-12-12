using Microsoft.EntityFrameworkCore;
using SavePoint.Common.Helpers;
using SavePoint.DAL.Contexts;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Common;
using SavePoint.Entities.Games;
using SavePoint.Entities.Popularity;

namespace SavePoint.DAL.Repositories
{
	public class GameRepository : IGameRepository
	{
		private readonly ApplicationDbContext _context;

		/// <summary>Escapes LIKE wildcards (with \ as the escape character) so user input matches literally.</summary>
		internal static string EscapeLike(string value) =>
			value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");

		public GameRepository(ApplicationDbContext context)
		{
			_context = context;
		}

		public async Task<PagedResult<Game>> GetGames(
			int pageNumber = 1, 
			int pageSize = 20,
			string? search = null,
			string? sortBy = null,
			string? sortOrder = "asc",
			double? minRating = null,
			double? maxRating = null,
			int? fromYear = null,
			int? toYear = null,
			Guid[]? platformIds = null, 
			Guid[]? companyIds = null, 
			Guid[]? genreIds = null,
			bool includeAdult = false)
		{
			var query = _context.Games.AsQueryable();
			if (!includeAdult)
				query = query.Where(g => !g.IsAdult);

			// Text search in name and summary
			if (!string.IsNullOrWhiteSpace(search))
			{
				// lower(column) LIKE '%term%' matches the trigram indexes on lower("Name") and
				// lower("Summary") (migration AddGameSearchTrigramIndexes). Lower-case both sides:
				// PostgreSQL LIKE is case-sensitive. % and _ in the term are escaped, so they match literally.
				var pattern = "%" + EscapeLike(search.Trim().ToLowerInvariant()) + "%";
				query = query.Where(g => EF.Functions.Like(g.Name.ToLower(), pattern, "\\") ||
									   (g.Summary != null && EF.Functions.Like(g.Summary.ToLower(), pattern, "\\")));
			}

			// Rating range filtering
			if (minRating.HasValue)
			{
				query = query.Where(g => g.Rating >= minRating.Value);
			}

			if (maxRating.HasValue)
			{
				query = query.Where(g => g.Rating <= maxRating.Value);
			}

			// Release year range filtering
			if (fromYear.HasValue)
			{
				query = query.Where(g => g.ReleaseDate.Year >= fromYear.Value);
			}

			if (toYear.HasValue)
			{
				query = query.Where(g => g.ReleaseDate.Year <= toYear.Value);
			}

			// Multiple platform filtering by ID - game must have at least one of the specified platforms
			if (platformIds != null && platformIds.Length > 0)
			{
				query = query.Where(g => g.GamePlatforms.Any(gp => platformIds.Contains(gp.PlatformId)));
			}

			// Multiple company filtering by ID - game must have at least one of the specified companies
			if (companyIds != null && companyIds.Length > 0)
			{
				query = query.Where(g => g.GameCompanies.Any(gc => companyIds.Contains(gc.CompanyId)));
			}

			// Multiple genre filtering by ID - game must have at least one of the specified genres
			if (genreIds != null && genreIds.Length > 0)
			{
				query = query.Where(g => g.GameGenres.Any(gg => genreIds.Contains(gg.GenreId)));
			}

			// Include related data only if we need it for filtering or if no filtering is applied
			// Note: When filtering by IDs, we don't need to include the related entities for filtering,
			// but we might want them for the response. Let's include them conditionally.
			var needsIncludes = (platformIds != null && platformIds.Length > 0) || 
								(companyIds != null && companyIds.Length > 0) || 
								(genreIds != null && genreIds.Length > 0);

			if (needsIncludes)
			{
				query = query.Include(g => g.GamePlatforms)
							 .ThenInclude(gp => gp.Platform)
							 .Include(g => g.GameCompanies)
							 .ThenInclude(gc => gc.Company)
							 .Include(g => g.GameGenres)
							 .ThenInclude(gg => gg.Genre);
			}

		// Apply sorting
		query = ApplySorting(query, sortBy, sortOrder);

			var totalCount = await query.CountAsync();

			var items = await query
				.Skip((pageNumber - 1) * pageSize)
				.Take(pageSize)
				.ToListAsync();

			return new PagedResult<Game>
			{
				Items = items,
				TotalCount = totalCount,
				PageNumber = pageNumber,
				PageSize = pageSize
			};
		}

		private IQueryable<Game> ApplySorting(IQueryable<Game> query, string? sortBy, string? sortOrder)
		{
			var isDescending = sortOrder?.ToLower() == "desc";

			return sortBy?.ToLower() switch
			{
				"name" => isDescending 
					? query.OrderByDescending(g => g.Name)
					: query.OrderBy(g => g.Name),
				
				"rating" => isDescending 
					? query.OrderByDescending(g => g.Rating)
					: query.OrderBy(g => g.Rating),
				
				"releasedate" => isDescending
					? query.OrderByDescending(g => g.ReleaseDate)
					: query.OrderBy(g => g.ReleaseDate),

				// Most visited on IGDB (popularity type 1), the same signal as the home page's
				// "Most visited" row. Games without that score sort last; name breaks ties.
				"popularity" => isDescending
					? query
						.OrderByDescending(g => g.Popularities.Where(p => p.PopularityType == 1).Max(p => (decimal?)p.PopularityScore) ?? -1)
						.ThenBy(g => g.Name)
					: query
						.OrderBy(g => g.Popularities.Where(p => p.PopularityType == 1).Max(p => (decimal?)p.PopularityScore) ?? decimal.MaxValue)
						.ThenBy(g => g.Name),

				// Default sorting by name ascending
				_ => query.OrderBy(g => g.Name)
			};
		}

		public async Task InsertOrUpdateAsync(Game game)
		{
			var existing = game.ExternalId.HasValue ? await GetByExternalIdAsync(game.ExternalId) : null;
			// An IGDB game that was first created from Steam's store data: fill in that row, don't add a second.
			if (existing == null && game.ExternalId.HasValue && game.SteamAppId is int steamAppId)
				existing = await GetSteamOnlyBySteamAppIdAsync(steamAppId);

			if (existing == null)
			{
				// Add new game and its relationships
				await _context.Games.AddAsync(game);
			}
			else
			{
				existing.ExternalId = game.ExternalId ?? existing.ExternalId;
				existing.Name = game.Name;
				existing.Summary = game.Summary;
				existing.CoverUrl = game.CoverUrl;
				existing.Rating = game.Rating;
				existing.ReleaseDate = game.ReleaseDate;
				existing.SteamAppId = game.SteamAppId ?? existing.SteamAppId;
				// Sticky: a flag from Steam's store data (or an earlier import) is not undone by an IGDB update without it.
				existing.IsAdult = existing.IsAdult || game.IsAdult;
				existing.UpdatedAt = DateTime.UtcNow;

				// Update GameGenres
				var newGenreIds = game.GameGenres.Select(gg => gg.GenreId).ToHashSet();
				var toRemove = existing.GameGenres.Where(gg => !newGenreIds.Contains(gg.GenreId)).ToList();
				_context.GameGenres.RemoveRange(toRemove);

				var existingGenreIds = existing.GameGenres.Select(gg => gg.GenreId).ToHashSet();
				var toAdd = game.GameGenres.Where(gg => !existingGenreIds.Contains(gg.GenreId)).ToList();
				foreach (var gg in toAdd)
				{
					existing.GameGenres.Add(new GameGenre
					{
						GameId = existing.Id,
						GenreId = gg.GenreId
					});
				}

				// Update GamePlatforms
				var newPlatformIds = game.GamePlatforms.Select(gp => gp.PlatformId).ToHashSet();
				var platformsToRemove = existing.GamePlatforms.Where(gp => !newPlatformIds.Contains(gp.PlatformId)).ToList();
				_context.GamePlatforms.RemoveRange(platformsToRemove);

				var existingPlatformIds = existing.GamePlatforms.Select(gp => gp.PlatformId).ToHashSet();
				var platformsToAdd = game.GamePlatforms.Where(gp => !existingPlatformIds.Contains(gp.PlatformId)).ToList();
				foreach (var gp in platformsToAdd)
				{
					existing.GamePlatforms.Add(new GamePlatform
					{
						GameId = existing.Id,
						PlatformId = gp.PlatformId
					});
				}

				// Update GameCompanies
				var newCompanyRoles = game.GameCompanies.Select(gc => new { gc.CompanyId, gc.Role }).ToHashSet();
				var companiesToRemove = existing.GameCompanies.Where(gc => !newCompanyRoles.Contains(new { gc.CompanyId, gc.Role })).ToList();
				_context.GameCompanies.RemoveRange(companiesToRemove);

				var existingCompanyRoles = existing.GameCompanies.Select(gc => new { gc.CompanyId, gc.Role }).ToHashSet();
				var companiesToAdd = game.GameCompanies.Where(gc => !existingCompanyRoles.Contains(new { gc.CompanyId, gc.Role })).ToList();
				foreach (var gc in companiesToAdd)
				{
					existing.GameCompanies.Add(new GameCompany
					{
						GameId = existing.Id,
						CompanyId = gc.CompanyId,
						Role = gc.Role
					});
				}

				// Update Popularities if provided
				if (game.Popularities?.Any() == true)
				{
					// Remove existing popularities that are not in the new set
					var newPopularityTypes = game.Popularities.Select(p => p.PopularityType).ToHashSet();
					var popularitiesToRemove = existing.Popularities
						.Where(p => !newPopularityTypes.Contains(p.PopularityType))
						.ToList();
					_context.Popularities.RemoveRange(popularitiesToRemove);

					// Add or update popularities
					var existingPopularityTypes = existing.Popularities.Select(p => p.PopularityType).ToHashSet();
					foreach (var newPop in game.Popularities)
					{
						var existingPop = existing.Popularities
							.FirstOrDefault(p => p.PopularityType == newPop.PopularityType);
						
						if (existingPop != null)
						{
							// Update existing
							existingPop.PopularityScore = newPop.PopularityScore;
							existingPop.UpdatedAt = DateTime.UtcNow;
						}
						else
						{
							// Add new
							existing.Popularities.Add(new Popularity
							{
								Id = Guid.NewGuid(),
								GameId = existing.Id,
								ExternalGameId = newPop.ExternalGameId,
								PopularityScore = newPop.PopularityScore,
								PopularityType = newPop.PopularityType,
								CreatedAt = DateTime.UtcNow,
								UpdatedAt = DateTime.UtcNow
							});
						}
					}
				}

				_context.Games.Update(existing);
			}

			await _context.SaveChangesAsync();
		}

		public async Task<HashSet<long>> GetExistingExternalIdsAsync(IEnumerable<long> externalIds)
		{
			var existingIds = await _context.Games
				.Where(g => g.ExternalId.HasValue && externalIds.Contains(g.ExternalId.Value))
				.Select(g => g.ExternalId!.Value)
				.ToListAsync();
			
			return new HashSet<long>(existingIds);
		}

		public async Task<HashSet<long>> GetAllExternalIdsAsync()
		{
			var ids = await _context.Games
				.AsNoTracking()
				.Where(g => g.ExternalId.HasValue)
				.Select(g => g.ExternalId!.Value)
				.ToListAsync();

			return new HashSet<long>(ids);
		}

		public async Task<Dictionary<long, Guid>> GetIdsByExternalIdsAsync(IEnumerable<long> externalIds)
		{
			var ids = externalIds.Distinct().ToList();
			// ExternalId has a unique index, so each IGDB id maps to one game.
			return await _context.Games
				.AsNoTracking()
				.Where(g => g.ExternalId.HasValue && ids.Contains(g.ExternalId.Value))
				.Select(g => new { ExternalId = g.ExternalId!.Value, g.Id })
				.ToDictionaryAsync(r => r.ExternalId, r => r.Id);
		}

		public async Task AddRangeAsync(IReadOnlyCollection<Game> games)
		{
			if (games.Count == 0)
				return;

			// IGDB games that already exist as Steam-only games (created from Steam's store data) update
			// those rows instead, so lists, reviews and the app id stay on one game.
			var steamAppIds = games
				.Where(g => g.ExternalId.HasValue && g.SteamAppId.HasValue)
				.Select(g => g.SteamAppId!.Value)
				.ToList();
			var steamOnly = steamAppIds.Count == 0 ? new HashSet<int>()
				: (await _context.Games.AsNoTracking()
					.Where(g => g.ExternalId == null && g.SteamAppId.HasValue && steamAppIds.Contains(g.SteamAppId.Value))
					.Select(g => g.SteamAppId!.Value)
					.ToListAsync()).ToHashSet();

			var toAdd = new List<Game>();
			foreach (var game in games)
			{
				if (game.ExternalId.HasValue && game.SteamAppId is int appId && steamOnly.Remove(appId))
				{
					await InsertOrUpdateAsync(game);
					_context.ChangeTracker.Clear();
				}
				else
				{
					toAdd.Add(game);
				}
			}

			if (toAdd.Count > 0)
			{
				await _context.Games.AddRangeAsync(toAdd);
				await _context.SaveChangesAsync();
			}
			_context.ChangeTracker.Clear();
		}

		public async Task<Guid> AddOrGetAsync(Game game)
		{
			if (game.ExternalId is not long externalId)
				throw new ArgumentException("The game needs an IGDB id.", nameof(game));

			try
			{
				await AddRangeAsync(new[] { game });
			}
			catch (DbUpdateException)
			{
				// Another request may have saved the same IGDB game first: the unique index on ExternalId
				// rejects this one. Return that game; anything else is a real failure.
				_context.ChangeTracker.Clear();
				var existing = await IdByExternalIdAsync(externalId);
				if (existing is Guid id)
					return id;
				throw;
			}

			// A Steam-only game merged with this one keeps its own id, so read the id back.
			return await IdByExternalIdAsync(externalId) ?? game.Id;
		}

		private async Task<Guid?> IdByExternalIdAsync(long externalId) =>
			await _context.Games.AsNoTracking()
				.Where(g => g.ExternalId == externalId)
				.Select(g => (Guid?)g.Id)
				.FirstOrDefaultAsync();

		/// <summary>A game created from Steam's store data (no IGDB id) with this Steam app id, with its links loaded.</summary>
		private async Task<Game?> GetSteamOnlyBySteamAppIdAsync(int steamAppId)
		{
			return await _context.Games
				.Include(g => g.GameGenres)
				.Include(g => g.GamePlatforms)
				.Include(g => g.GameCompanies)
				.Include(g => g.Popularities)
				.FirstOrDefaultAsync(g => g.ExternalId == null && g.SteamAppId == steamAppId);
		}

		public void ClearTracking() => _context.ChangeTracker.Clear();

		public async Task<int> SetAdultByExternalIdsAsync(IReadOnlyCollection<long> externalIds)
		{
			var total = 0;
			// Chunked so the IN list stays a sane size.
			foreach (var chunk in externalIds.Distinct().Chunk(1000))
			{
				total += await _context.Games
					.Where(g => !g.IsAdult && g.ExternalId.HasValue && chunk.Contains(g.ExternalId.Value))
					.ExecuteUpdateAsync(s => s.SetProperty(g => g.IsAdult, true).SetProperty(g => g.UpdatedAt, DateTime.UtcNow));
			}
			return total;
		}

		public async Task<List<int>> GetSteamOnlyAppIdsAsync()
		{
			return await _context.Games
				.AsNoTracking()
				.Where(g => g.ExternalId == null && g.SteamAppId.HasValue)
				.Select(g => g.SteamAppId!.Value)
				.OrderBy(id => id)
				.ToListAsync();
		}

		public async Task<int> SetAdultBySteamAppIdsAsync(IReadOnlyCollection<int> steamAppIds)
		{
			if (steamAppIds.Count == 0)
				return 0;
			var ids = steamAppIds.Distinct().ToList();
			return await _context.Games
				.Where(g => !g.IsAdult && g.SteamAppId.HasValue && ids.Contains(g.SteamAppId.Value))
				.ExecuteUpdateAsync(s => s.SetProperty(g => g.IsAdult, true).SetProperty(g => g.UpdatedAt, DateTime.UtcNow));
		}

		public async Task<List<long>> GetExternalIdsWithoutRatingAsync()
		{
			return await _context.Games
				.Where(g => g.ExternalId.HasValue && g.Rating == 0)
				.Select(g => g.ExternalId!.Value)
				.ToListAsync();
		}

		public async Task<int> SetRatingsByExternalIdAsync(IReadOnlyDictionary<long, double> ratingsByExternalId)
		{
			// One query to load the batch and one batched save, instead of a statement per game.
			var ids = ratingsByExternalId.Keys.ToList();
			var games = await _context.Games
				.Where(g => g.ExternalId.HasValue && ids.Contains(g.ExternalId.Value))
				.ToListAsync();

			var now = DateTime.UtcNow;
			foreach (var game in games)
			{
				game.Rating = ratingsByExternalId[game.ExternalId!.Value];
				game.UpdatedAt = now;
			}

			await _context.SaveChangesAsync();
			return games.Count;
		}

		public async Task<List<long>> GetExternalIdsWithoutSteamAppIdAsync()
		{
			return await _context.Games
				.Where(g => g.ExternalId.HasValue && g.SteamAppId == null)
				.Select(g => g.ExternalId!.Value)
				.ToListAsync();
		}

		public async Task<int> SetSteamAppIdsByExternalIdAsync(IReadOnlyDictionary<long, int> steamAppIdsByExternalId)
		{
			var ids = steamAppIdsByExternalId.Keys.ToList();
			var games = await _context.Games
				.Where(g => g.ExternalId.HasValue && ids.Contains(g.ExternalId.Value))
				.ToListAsync();

			var now = DateTime.UtcNow;
			foreach (var game in games)
			{
				game.SteamAppId = steamAppIdsByExternalId[game.ExternalId!.Value];
				game.UpdatedAt = now;
			}

			await _context.SaveChangesAsync();
			// Loaded only to update; don't keep them around for the rest of a long job or request.
			foreach (var game in games)
				_context.Entry(game).State = EntityState.Detached;
			return games.Count;
		}

		public async Task<Dictionary<int, Guid>> GetIdsBySteamAppIdsAsync(IEnumerable<int> steamAppIds)
		{
			var ids = steamAppIds.Distinct().ToList();
			var rows = await _context.Games
				.AsNoTracking()
				.Where(g => g.SteamAppId.HasValue && ids.Contains(g.SteamAppId.Value))
				.Select(g => new { AppId = g.SteamAppId!.Value, g.Id })
				.ToListAsync();

			return rows
				.GroupBy(r => r.AppId)
				.ToDictionary(grp => grp.Key, grp => grp.First().Id);
		}

		public async Task<List<long>> GetExternalIdsWithoutPsnTitlesAsync()
		{
			return await _context.Games
				.Where(g => g.ExternalId.HasValue && !g.PsnTitles.Any())
				.Select(g => g.ExternalId!.Value)
				.ToListAsync();
		}

		public async Task<int> AddPsnTitleIdsByExternalIdAsync(IReadOnlyDictionary<long, IReadOnlyCollection<string>> titleIdsByExternalId)
		{
			try
			{
				return await TryAddPsnTitleIdsAsync(titleIdsByExternalId);
			}
			catch (DbUpdateException)
			{
				// A concurrent writer inserted the same (GameId, TitleId). Drop what we tracked and re-read once.
				_context.ChangeTracker.Clear();
				return await TryAddPsnTitleIdsAsync(titleIdsByExternalId);
			}
		}

		private async Task<int> TryAddPsnTitleIdsAsync(IReadOnlyDictionary<long, IReadOnlyCollection<string>> titleIdsByExternalId)
		{
			var ids = titleIdsByExternalId.Keys.ToList();
			var games = await _context.Games
				.Include(g => g.PsnTitles)
				.Where(g => g.ExternalId.HasValue && ids.Contains(g.ExternalId.Value))
				.ToListAsync();

			try
			{
				var added = 0;
				var now = DateTime.UtcNow;
				foreach (var game in games)
				{
					var known = game.PsnTitles.Select(t => t.TitleId).ToHashSet();
					foreach (var titleId in titleIdsByExternalId[game.ExternalId!.Value].Distinct())
					{
						if (!known.Add(titleId)) continue;
						game.PsnTitles.Add(new GamePsnTitle { GameId = game.Id, TitleId = titleId });
						game.UpdatedAt = now;
						added++;
					}
				}

				await _context.SaveChangesAsync();
				return added;
			}
			finally
			{
				// Loaded only to update (and nothing may stay tracked after a failure); don't keep them around
				// for the rest of a long job or request.
				foreach (var game in games)
				{
					foreach (var title in game.PsnTitles)
						_context.Entry(title).State = EntityState.Detached;
					_context.Entry(game).State = EntityState.Detached;
				}
			}
		}

		public async Task<Dictionary<string, Guid>> GetIdsByPsnTitleIdsAsync(IEnumerable<string> titleIds)
		{
			var ids = titleIds.Distinct().ToList();
			var rows = await _context.GamePsnTitles
				.AsNoTracking()
				.Where(t => ids.Contains(t.TitleId))
				.Select(t => new { t.TitleId, t.GameId })
				.ToListAsync();

			return rows
				.GroupBy(r => r.TitleId)
				.ToDictionary(grp => grp.Key, grp => grp.First().GameId);
		}

		public async Task<Dictionary<string, Guid>> GetPlayStationIdsByNormalisedNameAsync(IEnumerable<string> normalisedNames)
		{
			var wanted = normalisedNames.ToHashSet();
			// Narrow to PlayStation games in SQL; the name normalisation happens in memory.
			var games = await _context.Games
				.AsNoTracking()
				.Where(g => g.GamePlatforms.Any(gp => gp.Platform.Name.Contains("PlayStation") || gp.Platform.Name == "PS Vita"))
				.Select(g => new { g.Id, g.Name })
				.ToListAsync();

			return games
				.GroupBy(g => PsnNames.Normalise(g.Name))
				.Where(grp => wanted.Contains(grp.Key) && grp.Count() == 1)
				.ToDictionary(grp => grp.Key, grp => grp.Single().Id);
		}

		public async Task<Game?> GetByExternalIdAsync(long? externalId)
		{
			return await _context.Games
				.Include(g => g.GameGenres)
				.Include(g => g.GamePlatforms)
				.Include(g => g.GameCompanies)
				.Include(g => g.Popularities)
				.FirstOrDefaultAsync(x => x.ExternalId == externalId);
		}

		public async Task<Game?> GetByIdWithDetailsAsync(Guid id)
		{
			return await _context.Games
				.Include(g => g.GameGenres)
					.ThenInclude(gg => gg.Genre)
				.Include(g => g.GamePlatforms)
					.ThenInclude(gp => gp.Platform)
				.Include(g => g.GameCompanies)
					.ThenInclude(gc => gc.Company)
				.Include(g => g.Reviews)
				.Include(g => g.Popularities)
				.FirstOrDefaultAsync(g => g.Id == id);
		}

		public async Task<List<Game>> GetAllAsync()
		{
			return await _context.Games
				.Include(g => g.GameGenres)
				.Include(g => g.GamePlatforms)
				.Include(g => g.GameCompanies)
				.ToListAsync();
		}

		public async Task<PagedResult<Game>> GetPopularGames(int popularityType, int pageNumber = 1, int pageSize = 20, bool includeAdult = false)
		{
			//get games ordered by popularity score by the popularity type
			var query = _context.Games
				.Include(g => g.GameGenres)
					.ThenInclude(gg => gg.Genre)
				.Include(g => g.GamePlatforms)
					.ThenInclude(gp => gp.Platform)
				.Include(g => g.GameCompanies)
					.ThenInclude(gc => gc.Company)
			.Include(g => g.Popularities)
			.Where(g => g.Popularities.Any(p => p.PopularityType == popularityType))
			.Where(g => includeAdult || !g.IsAdult)
			.OrderByDescending(g => g.Popularities
				.Where(p => p.PopularityType == popularityType)
				.Max(p => (double)p.PopularityScore));

					var totalCount = await query.CountAsync();
					var items = await query
							.Skip((pageNumber - 1) * pageSize)
							.Take(pageSize)
							.ToListAsync();

			return new PagedResult<Game>
			{
				Items = items,
				TotalCount = totalCount,
				PageNumber = pageNumber,
				PageSize = pageSize
			};
		}
	}
}