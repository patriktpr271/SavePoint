using FluentAssertions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Lists;

namespace SavePoint.Tests.Services
{
    /// <summary>Private-by-default lists and the content check on list names and descriptions.</summary>
    public class UserListServiceModerationTests
    {
        private const string Owner = "owner";
        private const string BadText = "bad words";

        private readonly Mock<IUserListRepository> _lists = new();
        private readonly Mock<IContentModerationService> _moderation = new();
        private readonly UserListService _service;
        private readonly List<UserList> _created = new();

        public UserListServiceModerationTests()
        {
            _moderation.Setup(m => m.CheckAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Pass());
            _moderation.Setup(m => m.CheckAsync(BadText, It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Reject("hate"));
            _lists.Setup(r => r.CreateAsync(It.IsAny<UserList>())).ReturnsAsync((UserList l) => { _created.Add(l); return l; });
            _lists.Setup(r => r.UpdateAsync(It.IsAny<UserList>())).ReturnsAsync((UserList l) => l);
            _service = new UserListService(_lists.Object, new Mock<IGameRepository>().Object, new Mock<IListReportRepository>().Object, _moderation.Object);
        }

        private UserList GivenList(string name = "My list", string description = "", bool isDefault = false, string? flag = null)
        {
            var list = new UserList
            {
                Id = Guid.NewGuid(), UserId = Owner, Name = name, Description = description, IsDefault = isDefault,
                ModerationFlag = flag, ModerationCheckedAt = flag == null ? null : DateTime.UtcNow.AddDays(-1),
            };
            _lists.Setup(r => r.GetByIdAsync(list.Id)).ReturnsAsync(list);
            return list;
        }

        [Fact]
        public void New_list_dtos_default_to_private()
        {
            new CreateUserListDto().IsPublic.Should().BeFalse();
            new UpdateUserListDto().IsPublic.Should().BeFalse();
            new UserList().IsPublic.Should().BeFalse();
        }

        [Fact]
        public async Task Built_in_lists_are_created_private()
        {
            await _service.CreateDefaultListsForUserAsync(Owner);

            _created.Should().HaveCount(2);
            _created.Should().OnlyContain(l => l.IsDefault && !l.IsPublic && l.ModerationCheckedAt != null);
        }

        [Fact]
        public async Task Create_rejects_an_offensive_name()
        {
            var act = () => _service.CreateListAsync(new CreateUserListDto { Name = BadText }, Owner);

            (await act.Should().ThrowAsync<BusinessException>()).Which.ErrorCode.Should().Be(UserListService.NameNotAllowedCode);
            _lists.Verify(r => r.CreateAsync(It.IsAny<UserList>()), Times.Never);
        }

        [Fact]
        public async Task Create_rejects_an_offensive_description()
        {
            var act = () => _service.CreateListAsync(new CreateUserListDto { Name = "Fine", Description = BadText }, Owner);

            (await act.Should().ThrowAsync<BusinessException>()).Which.ErrorCode.Should().Be(UserListService.DescriptionNotAllowedCode);
        }

        [Fact]
        public async Task Create_records_a_full_check()
        {
            await _service.CreateListAsync(new CreateUserListDto { Name = "Fine", Description = "Also fine" }, Owner);

            _created.Single().ModerationCheckedAt.Should().NotBeNull();
            _created.Single().ModerationFlag.Should().BeNull();
        }

        [Fact]
        public async Task Create_while_api_is_down_saves_but_leaves_the_list_for_the_scan()
        {
            _moderation.Setup(m => m.CheckAsync("Fine", It.IsAny<CancellationToken>())).ReturnsAsync(ModerationResult.Pass(fullyChecked: false));

            await _service.CreateListAsync(new CreateUserListDto { Name = "Fine" }, Owner);

            _created.Single().ModerationCheckedAt.Should().BeNull();
        }

        [Fact]
        public async Task Update_rejects_an_offensive_new_name()
        {
            var list = GivenList();

            var act = () => _service.UpdateListAsync(list.Id, new UpdateUserListDto { Name = BadText }, Owner);

            (await act.Should().ThrowAsync<BusinessException>()).Which.ErrorCode.Should().Be(UserListService.NameNotAllowedCode);
            list.Name.Should().Be("My list");
            _lists.Verify(r => r.UpdateAsync(It.IsAny<UserList>()), Times.Never);
        }

        [Fact]
        public async Task Update_with_unchanged_text_skips_the_check_and_keeps_the_flag()
        {
            var list = GivenList(name: "Old name", description: "Old", flag: "name: hate");

            await _service.UpdateListAsync(list.Id, new UpdateUserListDto { Name = "Old name", Description = "Old", IsPublic = true }, Owner);

            _moderation.Verify(m => m.CheckAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            list.IsPublic.Should().BeTrue();
            list.ModerationFlag.Should().Be("name: hate");
        }

        [Fact]
        public async Task Update_with_clean_new_text_clears_an_old_flag()
        {
            var list = GivenList(name: "Old name", flag: "name: blocked word");

            await _service.UpdateListAsync(list.Id, new UpdateUserListDto { Name = "New name" }, Owner);

            list.Name.Should().Be("New name");
            list.ModerationFlag.Should().BeNull();
            list.ModerationCheckedAt.Should().NotBeNull();
        }

        [Fact]
        public async Task Built_in_list_can_be_made_public_and_only_its_description_is_checked()
        {
            var list = GivenList(name: "Finished", isDefault: true);

            await _service.UpdateListAsync(list.Id, new UpdateUserListDto { Name = "ignored", Description = "My finished games", IsPublic = true }, Owner);

            list.IsPublic.Should().BeTrue();
            list.Name.Should().Be("Finished");
            list.Description.Should().Be("My finished games");
            _moderation.Verify(m => m.CheckAsync("ignored", It.IsAny<CancellationToken>()), Times.Never);
            _moderation.Verify(m => m.CheckAsync("My finished games", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Built_in_list_rejects_an_offensive_description()
        {
            var list = GivenList(name: "Finished", isDefault: true);

            var act = () => _service.UpdateListAsync(list.Id, new UpdateUserListDto { Name = "Finished", Description = BadText }, Owner);

            (await act.Should().ThrowAsync<BusinessException>()).Which.ErrorCode.Should().Be(UserListService.DescriptionNotAllowedCode);
        }
    }
}
