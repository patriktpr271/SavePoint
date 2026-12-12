using SavePoint.Common.Dtos.Games;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Dtos.Lookups;
using SavePoint.Common.Dtos.Reviews;
using SavePoint.Common.Dtos.Users;
using SavePoint.Entities.Games;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Reviews;
using SavePoint.Entities.Users;

namespace SavePoint.BusinessLogic.Mappings
{
    /// <summary>
    /// Entity ↔ DTO mappings, written out by hand (they replaced AutoMapper, whose patched versions
    /// need a commercial licence). Navigation properties that weren't loaded map to empty values.
    /// </summary>
    public static class DtoMappings
    {
        // ---- Games ------------------------------------------------------------------------------

        public static GameCardDto ToCardDto(this Game game) => new()
        {
            Id = game.Id,
            Name = game.Name,
            CoverUrl = game.CoverUrl,
            Rating = game.Rating,
            ReleaseDate = game.ReleaseDate,
            SteamAppId = game.SteamAppId,
            IsAdult = game.IsAdult,
            // PopularityScore is set by the service where it applies.
        };

        public static List<GameCardDto> ToCardDtos(this IEnumerable<Game> games) =>
            games.Select(ToCardDto).ToList();

        public static GameDetailDto ToDetailDto(this Game game) => new()
        {
            Id = game.Id,
            Name = game.Name,
            CoverUrl = game.CoverUrl,
            Rating = game.Rating,
            ReleaseDate = game.ReleaseDate,
            SteamAppId = game.SteamAppId,
            IsAdult = game.IsAdult,
            Summary = game.Summary,
            ReviewCount = game.Reviews.Count,
            AverageUserRating = game.Reviews.Count > 0 ? game.Reviews.Average(r => r.Rating) : 0.0,
            Genres = game.GameGenres
                .Where(gg => gg.Genre != null)
                .Select(gg => gg.Genre.ToDto())
                .ToList(),
            Platforms = game.GamePlatforms
                .Where(gp => gp.Platform != null)
                .Select(gp => gp.Platform.ToDto())
                .ToList(),
            Companies = game.GameCompanies
                .Where(gc => gc.Company != null)
                .Select(gc => new CompanyGameDto { Id = gc.Company.Id, Name = gc.Company.Name, Role = gc.Role.ToString() })
                .ToList(),
        };

        // ---- Lookups ----------------------------------------------------------------------------

        public static GenreDto ToDto(this Genre genre) => new() { Id = genre.Id, Name = genre.Name };

        public static PlatformDto ToDto(this Platform platform) =>
            new() { Id = platform.Id, Name = platform.Name, Abbreviation = platform.Abbreviation };

        public static CompanyDto ToDto(this Company company) => new() { Id = company.Id, Name = company.Name };

        // ---- Reviews ----------------------------------------------------------------------------

        public static ReviewDto ToDto(this Review review) => new()
        {
            Id = review.Id,
            UserId = review.UserId ?? string.Empty,
            UserDisplayName = review.User?.DisplayName ?? string.Empty,
            UserName = review.User?.UserName ?? string.Empty,
            GameId = review.GameId,
            GameName = review.Game?.Name ?? string.Empty,
            Rating = review.Rating,
            Content = review.Content,
            CreatedAt = review.CreatedAt,
            UpdatedAt = review.UpdatedAt,
        };

        public static List<ReviewDto> ToDtos(this IEnumerable<Review> reviews) =>
            reviews.Select(ToDto).ToList();

        // ---- Lists ------------------------------------------------------------------------------

        public static UserListDto ToDto(this UserList list) => new()
        {
            Id = list.Id,
            Name = list.Name,
            Description = list.Description,
            UserId = list.UserId,
            UserDisplayName = list.User?.DisplayName ?? string.Empty,
            UserName = list.User?.UserName ?? string.Empty,
            IsPublic = list.IsPublic,
            IsDefault = list.IsDefault,
            DefaultListType = list.DefaultListType,
            VoteScore = list.VoteScore,
            UpvoteCount = list.UpvoteCount,
            DownvoteCount = list.DownvoteCount,
            ItemCount = list.UserListItems.Count,
            CreatedAt = list.CreatedAt,
            UpdatedAt = list.UpdatedAt,
            Games = list.UserListItems
                .Where(item => item.Game != null)
                .Select(item => item.Game.ToCardDto())
                .ToList(),
            // CurrentUserVote is set by the service.
        };

        public static List<UserListDto> ToDtos(this IEnumerable<UserList> lists) =>
            lists.Select(ToDto).ToList();

        /// <summary>A new, non-default list from the create form. Id, owner and dates are set by the caller.</summary>
        public static UserList ToEntity(this CreateUserListDto dto) => new()
        {
            Name = dto.Name,
            Description = dto.Description ?? string.Empty,
            IsPublic = dto.IsPublic,
        };

        // ---- Users ------------------------------------------------------------------------------

        /// <summary>A new account from the sign-up form. The password is handled by Identity.</summary>
        public static ApplicationUser ToNewUser(this RegisterDto dto) => new()
        {
            UserName = dto.UserName,
            Email = dto.Email,
            DisplayName = dto.DisplayName,
            Bio = string.Empty,
            EmailConfirmed = false,
            LockoutEnabled = true,
        };
    }
}
