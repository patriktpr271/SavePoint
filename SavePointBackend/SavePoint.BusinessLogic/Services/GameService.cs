using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Common;
using SavePoint.Common.Dtos.Games;

namespace SavePoint.BusinessLogic.Services
{
	public class GameService : IGameService
	{
		private readonly IGameRepository _gameRepository;

		public GameService(IGameRepository gameRepository)
		{
			_gameRepository = gameRepository;
		}

		public async Task<PagedResult<GameCardDto>> GetGames(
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
			bool includeAdult = false)
		{
			var gameResult = await _gameRepository.GetGames(
				pageNumber, 
				pageSize, 
				search, 
				sortBy,
				sortOrder,
				minRating, 
				maxRating, 
				fromYear,
				toYear,
				platformIds,
				companyIds,
				genreIds,
				includeAdult);
			
			var gameCardDtos = gameResult.Items.ToCardDtos();
			
			// No popularity scores needed for general game listings
			// PopularityScore will remain null for all items

			return new PagedResult<GameCardDto>
			{
				Items = gameCardDtos,
				TotalCount = gameResult.TotalCount,
				PageNumber = gameResult.PageNumber,
				PageSize = gameResult.PageSize
			};
		}

		public async Task<PagedResult<GameCardDto>> GetPopularGames(int popularityType, int pageNumber = 1, int pageSize = 20, bool includeAdult = false)
		{
			var gameResult = await _gameRepository.GetPopularGames(popularityType, pageNumber, pageSize, includeAdult);
			
			var gameCardDtos = gameResult.Items.ToCardDtos();
			
			// Add popularity scores manually since they're context-specific
			foreach (var dto in gameCardDtos)
			{
				var game = gameResult.Items.First(g => g.Id == dto.Id);
				dto.PopularityScore = game.Popularities
					.Where(p => p.PopularityType == popularityType)
					.FirstOrDefault()?.PopularityScore;
			}

			return new PagedResult<GameCardDto>
			{
				Items = gameCardDtos,
				TotalCount = gameResult.TotalCount,
				PageNumber = gameResult.PageNumber,
				PageSize = gameResult.PageSize
			};
		}

		public async Task<GameDetailDto?> GetGameById(Guid id)
		{
			var game = await _gameRepository.GetByIdWithDetailsAsync(id);
			if (game == null)
				return null;

			var gameDetailDto = game.ToDetailDto();
			
			// Add popularity score from the highest priority popularity type available
			var topPopularity = game.Popularities.OrderByDescending(p => p.PopularityScore).FirstOrDefault();
			gameDetailDto.PopularityScore = topPopularity?.PopularityScore;

			return gameDetailDto;
		}
	}
}
