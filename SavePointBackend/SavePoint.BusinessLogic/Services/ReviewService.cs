using SavePoint.BusinessLogic.Mappings;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Reviews;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Reviews;

namespace SavePoint.BusinessLogic.Services
{
    public class ReviewService : IReviewService
    {
        private readonly IReviewRepository _reviewRepository;
        private readonly IGameRepository _gameRepository;

        public ReviewService(IReviewRepository reviewRepository, IGameRepository gameRepository)
        {
            _reviewRepository = reviewRepository;
            _gameRepository = gameRepository;
        }

        public async Task<IEnumerable<ReviewDto>> GetAllAsync()
        {
            var reviews = await _reviewRepository.GetAllAsync();
            return reviews.ToDtos();
        }

        public async Task<ReviewDto> GetByIdAsync(Guid id)
        {
            var review = await _reviewRepository.GetByIdAsync(id);
            if (review == null)
                throw new NotFoundException("Review", id);
            
            return review.ToDto();
        }

        public async Task<IEnumerable<ReviewDto>> GetByGameIdAsync(Guid gameId)
        {
            var reviews = await _reviewRepository.GetByGameIdAsync(gameId);
            return reviews.ToDtos();
        }

        public async Task<IEnumerable<ReviewDto>> GetByUserIdAsync(string userId)
        {
            var reviews = await _reviewRepository.GetByUserIdAsync(userId);
            return reviews.ToDtos();
        }

        public async Task<ReviewDto?> GetUserReviewForGameAsync(string userId, Guid gameId)
        {
            var review = await _reviewRepository.GetUserReviewForGameAsync(userId, gameId);
            return review != null ? review.ToDto() : null;
        }

        public async Task<ReviewDto> CreateAsync(CreateReviewDto createDto, string userId)
        {
            // Check if game exists
            var game = await _gameRepository.GetByIdWithDetailsAsync(createDto.GameId);
            if (game == null)
                throw new NotFoundException("Game", createDto.GameId);

            // Check if user already has a review for this game
            var existingReview = await _reviewRepository.GetUserReviewForGameAsync(userId, createDto.GameId);
            if (existingReview != null)
                throw ConflictException.DuplicateReview(createDto.GameId, userId);

            var review = new Review
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                GameId = createDto.GameId,
                Rating = createDto.Rating,
                Content = createDto.Content,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var createdReview = await _reviewRepository.CreateAsync(review);
            
            // Reload with includes for mapping
            var reviewWithIncludes = await _reviewRepository.GetByIdAsync(createdReview.Id);
            return (reviewWithIncludes ?? throw new NotFoundException("Review", createdReview.Id)).ToDto();
        }

        public async Task<ReviewDto> UpdateAsync(Guid id, UpdateReviewDto updateDto, string userId)
        {
            var review = await _reviewRepository.GetByIdAsync(id);
            if (review == null)
                throw new NotFoundException("Review", id);

            // Check if the review belongs to the user
            if (review.UserId != userId)
                throw new ForbiddenException("update", "review");

            review.Rating = updateDto.Rating;
            review.Content = updateDto.Content;
            review.UpdatedAt = DateTime.UtcNow;

            var updatedReview = await _reviewRepository.UpdateAsync(review);
            
            // Reload with includes for mapping
            var reviewWithIncludes = await _reviewRepository.GetByIdAsync(updatedReview.Id);
            return (reviewWithIncludes ?? throw new NotFoundException("Review", updatedReview.Id)).ToDto();
        }

        public async Task DeleteAsync(Guid id, string userId)
        {
            var review = await _reviewRepository.GetByIdAsync(id);
            if (review == null)
                throw new NotFoundException("Review", id);

            // Check if the review belongs to the user
            if (review.UserId != userId)
                throw new ForbiddenException("delete", "review");

            await _reviewRepository.DeleteAsync(id);
        }

        public async Task<bool> UserCanReviewGameAsync(string userId, Guid gameId)
        {
            // Check if game exists
            var game = await _gameRepository.GetByIdWithDetailsAsync(gameId);
            if (game == null)
                return false;

            // Check if user already has a review for this game
            var existingReview = await _reviewRepository.GetUserReviewForGameAsync(userId, gameId);
            return existingReview == null;
        }

        public async Task<double> GetAverageRatingForGameAsync(Guid gameId)
        {
            return await _reviewRepository.GetAverageRatingForGameAsync(gameId);
        }

        public async Task<int> GetReviewCountForGameAsync(Guid gameId)
        {
            return await _reviewRepository.GetReviewCountForGameAsync(gameId);
        }

        public async Task<(IEnumerable<ReviewDto> Reviews, int TotalCount)> GetPagedAsync(int pageNumber, int pageSize, Guid? gameId = null, string? userId = null, bool includeAdult = true)
        {
            var (reviews, totalCount) = await _reviewRepository.GetPagedAsync(pageNumber, pageSize, gameId, userId, includeAdult);
            var reviewDtos = reviews.ToDtos();
            return (reviewDtos, totalCount);
        }
    }
}