using FluentAssertions;
using Moq;
using SavePoint.BusinessLogic.Services;
using SavePoint.Common.Dtos.Lists;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Users;

namespace SavePoint.Tests.Services
{
    public class UserListServiceReportTests
    {
        private const string Reporter = "reporter";

        private readonly Mock<IUserListRepository> _lists = new();
        private readonly Mock<IGameRepository> _games = new();
        private readonly Mock<IListReportRepository> _reports = new();
        private readonly UserListService _service;

        public UserListServiceReportTests()
        {
            _service = new UserListService(_lists.Object, _games.Object, _reports.Object, TestModeration.AllowAll);
        }

        private UserList GivenList(bool isPublic = true, string owner = "owner", bool isDefault = false)
        {
            var list = new UserList
            {
                Id = Guid.NewGuid(), UserId = owner, IsPublic = isPublic, IsDefault = isDefault, Name = "List",
                User = new ApplicationUser { Id = owner, UserName = owner },
            };
            _lists.Setup(r => r.GetByIdAsync(list.Id)).ReturnsAsync(list);
            _lists.Setup(r => r.GetByIdWithDetailsAsync(list.Id)).ReturnsAsync(list);
            _lists.Setup(r => r.GetByIdWithGamesAsync(list.Id)).ReturnsAsync(list);
            return list;
        }

        private static ReportListDto Dto(string reason = "Offensive", string? note = null) => new() { Reason = reason, Note = note };

        [Fact]
        public async Task Report_OwnList_ThrowsForbidden()
        {
            var list = GivenList(owner: Reporter);

            var act = () => _service.ReportListAsync(list.Id, Dto(), Reporter);

            await act.Should().ThrowAsync<ForbiddenException>();
            _reports.Verify(r => r.AddAsync(It.IsAny<ListReport>()), Times.Never);
        }

        [Fact]
        public async Task Report_PrivateList_ThrowsForbidden()
        {
            var list = GivenList(isPublic: false);

            var act = () => _service.ReportListAsync(list.Id, Dto(), Reporter);

            await act.Should().ThrowAsync<ForbiddenException>();
        }

        [Fact]
        public async Task Report_MissingList_ThrowsNotFound()
        {
            var act = () => _service.ReportListAsync(Guid.NewGuid(), Dto(), Reporter);

            await act.Should().ThrowAsync<NotFoundException>();
        }

        [Theory]
        [InlineData("offensive")]
        [InlineData("Rude")]
        [InlineData("")]
        public async Task Report_UnknownReason_ThrowsBusinessException(string reason)
        {
            var list = GivenList();

            var act = () => _service.ReportListAsync(list.Id, Dto(reason), Reporter);

            (await act.Should().ThrowAsync<BusinessException>()).Which.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
            _reports.Verify(r => r.AddAsync(It.IsAny<ListReport>()), Times.Never);
        }

        [Fact]
        public async Task Report_AlreadyReported_ThrowsConflict()
        {
            var list = GivenList();
            _reports.Setup(r => r.ExistsAsync(list.Id, Reporter)).ReturnsAsync(true);

            var act = () => _service.ReportListAsync(list.Id, Dto(), Reporter);

            await act.Should().ThrowAsync<ConflictException>();
            _reports.Verify(r => r.AddAsync(It.IsAny<ListReport>()), Times.Never);
        }

        [Fact]
        public async Task Report_DefaultPublicList_IsSaved()
        {
            var list = GivenList(isDefault: true);
            ListReport? saved = null;
            _reports.Setup(r => r.AddAsync(It.IsAny<ListReport>())).Callback<ListReport>(r => saved = r);

            await _service.ReportListAsync(list.Id, Dto("Spam"), Reporter);

            saved.Should().NotBeNull();
            saved!.UserListId.Should().Be(list.Id);
            saved.ReporterUserId.Should().Be(Reporter);
            saved.Reason.Should().Be(ListReportReasons.Spam);
            saved.ResolvedAt.Should().BeNull();
        }

        [Theory]
        [InlineData("   ", null)]
        [InlineData(null, null)]
        [InlineData("  slur in title  ", "slur in title")]
        public async Task Report_Note_IsTrimmed_AndBlankBecomesNull(string? note, string? expected)
        {
            var list = GivenList();
            ListReport? saved = null;
            _reports.Setup(r => r.AddAsync(It.IsAny<ListReport>())).Callback<ListReport>(r => saved = r);

            await _service.ReportListAsync(list.Id, Dto(note: note), Reporter);

            saved!.Note.Should().Be(expected);
        }

        [Fact]
        public async Task GetList_WhenReportedByCurrentUser_SetsFlag()
        {
            var list = GivenList();
            _reports.Setup(r => r.ExistsAsync(list.Id, Reporter)).ReturnsAsync(true);

            (await _service.GetListByIdAsync(list.Id, Reporter)).CurrentUserHasReported.Should().BeTrue();
            (await _service.GetListWithGamesAsync(list.Id, Reporter)).CurrentUserHasReported.Should().BeTrue();
            (await _service.GetListByIdAsync(list.Id, "someone-else")).CurrentUserHasReported.Should().BeFalse();
        }
    }
}
