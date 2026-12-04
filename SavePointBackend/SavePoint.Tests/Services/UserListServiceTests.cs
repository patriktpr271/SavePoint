using AutoMapper;
using FluentAssertions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Games;
using SavePoint.Entities.Lists;

namespace SavePoint.Tests.Services
{
    public class UserListServiceTests
    {
        private readonly Mock<IUserListRepository> _lists = new();
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IMapper> _mapper = new();
        private readonly UserListService _service;

        public UserListServiceTests()
        {
            _service = new UserListService(_lists.Object, _games.Object, _mapper.Object);
        }

        private UserList GivenList(bool isPublic, string owner = "owner")
        {
            var list = new UserList { Id = Guid.NewGuid(), UserId = owner, IsPublic = isPublic, Name = "List" };
            _lists.Setup(r => r.GetByIdAsync(list.Id)).ReturnsAsync(list);
            return list;
        }

        [Fact]
        public async Task IsGameInList_PrivateList_ForStranger_IsForbidden()
        {
            var list = GivenList(isPublic: false);

            var act = () => _service.IsGameInListAsync(list.Id, Guid.NewGuid(), currentUserId: null);

            await act.Should().ThrowAsync<ForbiddenException>();
            _lists.Verify(r => r.IsGameInListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task IsGameInList_PrivateList_ForOwner_ReturnsAnswer()
        {
            var list = GivenList(isPublic: false);
            var gameId = Guid.NewGuid();
            _lists.Setup(r => r.IsGameInListAsync(list.Id, gameId)).ReturnsAsync(true);

            var result = await _service.IsGameInListAsync(list.Id, gameId, "owner");

            result.Should().BeTrue();
        }

        [Fact]
        public async Task IsGameInList_PublicList_ForAnyone_ReturnsAnswer()
        {
            var list = GivenList(isPublic: true);
            var gameId = Guid.NewGuid();
            _lists.Setup(r => r.IsGameInListAsync(list.Id, gameId)).ReturnsAsync(false);

            var result = await _service.IsGameInListAsync(list.Id, gameId);

            result.Should().BeFalse();
        }

        [Fact]
        public async Task IsGameInList_UnknownList_IsNotFound()
        {
            var act = () => _service.IsGameInListAsync(Guid.NewGuid(), Guid.NewGuid());

            await act.Should().ThrowAsync<NotFoundException>();
        }

        [Fact]
        public async Task CreateList_AtListLimit_IsRejected()
        {
            _lists.Setup(r => r.CountUserListsAsync("owner")).ReturnsAsync(UserListService.MaxListsPerUser);

            var act = () => _service.CreateListAsync(new CreateUserListDto { Name = "One more" }, "owner");

            await act.Should().ThrowAsync<BusinessException>();
            _lists.Verify(r => r.CreateAsync(It.IsAny<UserList>()), Times.Never);
        }

        [Fact]
        public async Task AddGame_ToFullList_IsRejected()
        {
            var list = GivenList(isPublic: true);
            var gameId = Guid.NewGuid();
            _games.Setup(r => r.GetByIdWithDetailsAsync(gameId)).ReturnsAsync(new Game { Id = gameId, Name = "Game" });
            _lists.Setup(r => r.CountListItemsAsync(list.Id)).ReturnsAsync(UserListService.MaxGamesPerList);

            var act = () => _service.AddGameToListAsync(list.Id, gameId, "owner");

            await act.Should().ThrowAsync<BusinessException>();
            _lists.Verify(r => r.AddGameToListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        }
    }
}
