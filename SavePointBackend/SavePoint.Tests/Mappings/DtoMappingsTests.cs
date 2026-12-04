using FluentAssertions;
using SavePoint.BusinessLogic.Mappings;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Dtos.Users;
using SavePoint.Common.Enums;
using SavePoint.Entities.Games;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Reviews;
using SavePoint.Entities.Users;

namespace SavePoint.Tests.Mappings
{
    public class DtoMappingsTests
    {
        private static Game NewGame(string name = "Game") => new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Summary = "About",
            CoverUrl = "https://images.igdb.com/x.jpg",
            Rating = 8.5,
            ReleaseDate = new DateTime(2020, 5, 1),
        };

        [Fact]
        public void Game_ToDetailDto_MapsRelationsAndRatings()
        {
            var game = NewGame();
            var genre = new Genre { Id = Guid.NewGuid(), Name = "RPG" };
            var platform = new Platform { Id = Guid.NewGuid(), Name = "PC", Abbreviation = "PC" };
            var company = new Company { Id = Guid.NewGuid(), Name = "Studio" };
            game.GameGenres.Add(new GameGenre { Genre = genre });
            game.GamePlatforms.Add(new GamePlatform { Platform = platform });
            game.GameCompanies.Add(new GameCompany { Company = company, Role = CompanyRole.Publisher });
            game.Reviews.Add(new Review { Rating = 4 });
            game.Reviews.Add(new Review { Rating = 5 });

            var dto = game.ToDetailDto();

            dto.Id.Should().Be(game.Id);
            dto.Name.Should().Be("Game");
            dto.Summary.Should().Be("About");
            dto.Rating.Should().Be(8.5);
            dto.ReviewCount.Should().Be(2);
            dto.AverageUserRating.Should().Be(4.5);
            dto.Genres.Should().ContainSingle(g => g.Id == genre.Id && g.Name == "RPG");
            dto.Platforms.Should().ContainSingle(p => p.Id == platform.Id && p.Abbreviation == "PC");
            dto.Companies.Should().ContainSingle(c => c.Id == company.Id && c.Role == "Publisher");
            dto.PopularityScore.Should().BeNull();
        }

        [Fact]
        public void Game_ToDetailDto_WithoutReviews_HasZeroAverage()
        {
            NewGame().ToDetailDto().AverageUserRating.Should().Be(0);
        }

        [Fact]
        public void UserList_ToDto_MapsOwnerCountsAndGames()
        {
            var game = NewGame("In list");
            var list = new UserList
            {
                Id = Guid.NewGuid(),
                Name = "Favourites",
                Description = "Best ones",
                UserId = "u1",
                User = new ApplicationUser { UserName = "patrik", DisplayName = "Patrik" },
                IsPublic = true,
                UpvoteCount = 3,
                DownvoteCount = 1,
                VoteScore = 2,
            };
            list.UserListItems.Add(new UserListItem { Game = game, GameId = game.Id });

            var dto = list.ToDto();

            dto.Name.Should().Be("Favourites");
            dto.UserName.Should().Be("patrik");
            dto.UserDisplayName.Should().Be("Patrik");
            dto.ItemCount.Should().Be(1);
            dto.VoteScore.Should().Be(2);
            dto.Games.Should().ContainSingle(g => g.Id == game.Id && g.Name == "In list");
            dto.CurrentUserVote.Should().BeNull();
        }

        [Fact]
        public void UserList_ToDto_WithoutLoadedNavigations_UsesEmptyValues()
        {
            var list = new UserList { Id = Guid.NewGuid(), Name = "L", UserId = "u1", User = null! };
            list.UserListItems.Add(new UserListItem { GameId = Guid.NewGuid(), Game = null! });

            var dto = list.ToDto();

            dto.UserName.Should().BeEmpty();
            dto.ItemCount.Should().Be(1);
            dto.Games.Should().BeEmpty();
        }

        [Fact]
        public void Review_ToDto_MapsUserAndGameNames()
        {
            var review = new Review
            {
                Id = Guid.NewGuid(),
                UserId = "u1",
                User = new ApplicationUser { UserName = "patrik", DisplayName = "Patrik" },
                GameId = Guid.NewGuid(),
                Game = NewGame("Reviewed"),
                Rating = 5,
                Content = "Great game, really",
            };

            var dto = review.ToDto();

            dto.UserId.Should().Be("u1");
            dto.UserName.Should().Be("patrik");
            dto.UserDisplayName.Should().Be("Patrik");
            dto.GameName.Should().Be("Reviewed");
            dto.Rating.Should().Be(5);
            dto.Content.Should().Be("Great game, really");
        }

        [Fact]
        public void CreateUserListDto_ToEntity_IsANonDefaultList()
        {
            var entity = new CreateUserListDto { Name = "New", Description = "Desc", IsPublic = false }.ToEntity();

            entity.Name.Should().Be("New");
            entity.Description.Should().Be("Desc");
            entity.IsPublic.Should().BeFalse();
            entity.IsDefault.Should().BeFalse();
            entity.DefaultListType.Should().BeNull();
        }

        [Fact]
        public void RegisterDto_ToNewUser_CopiesProfileButNeverThePassword()
        {
            var dto = new RegisterDto { UserName = "patrik", Email = "p@example.com", Password = "Secret123", DisplayName = "Patrik" };

            var user = dto.ToNewUser();

            user.UserName.Should().Be("patrik");
            user.Email.Should().Be("p@example.com");
            user.DisplayName.Should().Be("Patrik");
            user.Bio.Should().BeEmpty();
            user.EmailConfirmed.Should().BeFalse();
            user.LockoutEnabled.Should().BeTrue();
            user.PasswordHash.Should().BeNull();
        }
    }
}
