using Moq;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using SavePoint.BusinessLogic.Services;
using SavePoint.Common.Dtos.Admin;
using SavePoint.Common.Exceptions;
using SavePoint.DAL.Repositories.Interfaces;
using SavePoint.Entities.Admin;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Users;

namespace SavePoint.Tests.Services
{
    public class AdminServiceTests
    {
        private const string ActingAdminId = "admin-1";

        private readonly Mock<UserManager<ApplicationUser>> _userManager;
        private readonly Mock<IAdminRepository> _repository;
        private readonly AdminService _service;

        public AdminServiceTests()
        {
            var store = new Mock<IUserStore<ApplicationUser>>();
            _userManager = new Mock<UserManager<ApplicationUser>>(
                store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
            _repository = new Mock<IAdminRepository>();
            _service = new AdminService(_userManager.Object, _repository.Object);

            _userManager.Setup(m => m.SetLockoutEnabledAsync(It.IsAny<ApplicationUser>(), It.IsAny<bool>()))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.SetLockoutEndDateAsync(It.IsAny<ApplicationUser>(), It.IsAny<DateTimeOffset?>()))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.ResetAccessFailedCountAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.UpdateSecurityStampAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), AdminService.AdminRole))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), AdminService.AdminRole))
                .ReturnsAsync(IdentityResult.Success);
            _userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>()))
                .ReturnsAsync(IdentityResult.Success);
            _repository.Setup(r => r.GetUserAsync(It.IsAny<string>(), AdminService.AdminRole))
                .ReturnsAsync((string id, string _) => new AdminUserDto { Id = id });
        }

        private ApplicationUser GivenUser(string id, bool isAdmin = false, bool isLockedOut = false)
        {
            var user = new ApplicationUser { Id = id, UserName = id, Email = $"{id}@example.com", DisplayName = id };
            _userManager.Setup(m => m.FindByIdAsync(id)).ReturnsAsync(user);
            _userManager.Setup(m => m.IsInRoleAsync(user, AdminService.AdminRole)).ReturnsAsync(isAdmin);
            _userManager.Setup(m => m.IsLockedOutAsync(user)).ReturnsAsync(isLockedOut);
            return user;
        }

        [Fact]
        public async Task SetAdmin_RemovingOwnAdminAccess_Throws()
        {
            GivenUser(ActingAdminId, isAdmin: true);

            var act = () => _service.SetAdminAsync(ActingAdminId, false, ActingAdminId);

            await act.Should().ThrowAsync<BusinessException>();
            _userManager.Verify(m => m.RemoveFromRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task SetAdmin_PromotingUser_AddsRoleAndRefreshesStamp()
        {
            var user = GivenUser("user-1");

            var result = await _service.SetAdminAsync("user-1", true, ActingAdminId);

            result.Id.Should().Be("user-1");
            _userManager.Verify(m => m.AddToRoleAsync(user, AdminService.AdminRole), Times.Once);
            _userManager.Verify(m => m.UpdateSecurityStampAsync(user), Times.Once);
        }

        [Fact]
        public async Task SetAdmin_PromotingSuspendedUser_Throws()
        {
            GivenUser("user-1", isLockedOut: true);

            var act = () => _service.SetAdminAsync("user-1", true, ActingAdminId);

            await act.Should().ThrowAsync<BusinessException>();
        }

        [Fact]
        public async Task Suspend_Self_Throws()
        {
            GivenUser(ActingAdminId, isAdmin: true);

            var act = () => _service.SuspendAsync(ActingAdminId, ActingAdminId);

            await act.Should().ThrowAsync<BusinessException>();
        }

        [Fact]
        public async Task Suspend_AnotherAdmin_Throws()
        {
            GivenUser("admin-2", isAdmin: true);

            var act = () => _service.SuspendAsync("admin-2", ActingAdminId);

            await act.Should().ThrowAsync<BusinessException>();
            _userManager.Verify(m => m.SetLockoutEndDateAsync(It.IsAny<ApplicationUser>(), It.IsAny<DateTimeOffset?>()), Times.Never);
        }

        [Fact]
        public async Task Suspend_RegularUser_LocksIndefinitelyAndSignsOut()
        {
            var user = GivenUser("user-1");

            await _service.SuspendAsync("user-1", ActingAdminId);

            _userManager.Verify(m => m.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue), Times.Once);
            _userManager.Verify(m => m.UpdateSecurityStampAsync(user), Times.Once);
        }

        [Fact]
        public async Task Restore_ClearsLockout()
        {
            var user = GivenUser("user-1", isLockedOut: true);

            await _service.RestoreAsync("user-1", "admin-1");

            _userManager.Verify(m => m.SetLockoutEndDateAsync(user, null), Times.Once);
        }

        [Fact]
        public async Task Delete_Self_Throws()
        {
            GivenUser(ActingAdminId, isAdmin: true);

            var act = () => _service.DeleteAsync(ActingAdminId, ActingAdminId);

            await act.Should().ThrowAsync<BusinessException>();
            _userManager.Verify(m => m.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
        }

        [Fact]
        public async Task Delete_RegularUser_RemovesVotesThenUser()
        {
            var user = GivenUser("user-1");
            var calls = new List<string>();
            _repository.Setup(r => r.RemoveVotesByUserAsync("user-1")).Callback(() => calls.Add("votes")).Returns(Task.CompletedTask);
            _userManager.Setup(m => m.DeleteAsync(user)).Callback(() => calls.Add("user")).ReturnsAsync(IdentityResult.Success);

            await _service.DeleteAsync("user-1", ActingAdminId);

            calls.Should().Equal("votes", "user");
        }

        [Fact]
        public async Task Delete_UnknownUser_ThrowsNotFound()
        {
            _userManager.Setup(m => m.FindByIdAsync("missing")).ReturnsAsync((ApplicationUser?)null);

            var act = () => _service.DeleteAsync("missing", ActingAdminId);

            await act.Should().ThrowAsync<NotFoundException>();
        }
        [Fact]
        public async Task Delete_RegularUser_RemovesReportsBeforeDeleting()
        {
            var user = GivenUser("user-2");
            var calls = new List<string>();
            _repository.Setup(r => r.RemoveReportsByUserAsync("user-2")).Callback(() => calls.Add("reports")).Returns(Task.CompletedTask);
            _userManager.Setup(m => m.DeleteAsync(user)).Callback(() => calls.Add("user")).ReturnsAsync(IdentityResult.Success);

            await _service.DeleteAsync("user-2", ActingAdminId);

            calls.Should().Equal("reports", "user");
        }

        private UserList GivenList(string name = "My list", bool isDefault = false)
        {
            GivenUser(ActingAdminId, isAdmin: true);
            var owner = GivenUser("owner-1");
            var list = new UserList { Id = Guid.NewGuid(), Name = name, IsDefault = isDefault, UserId = owner.Id, User = owner };
            _repository.Setup(r => r.GetListWithOwnerAsync(list.Id)).ReturnsAsync(list);
            return list;
        }

        [Fact]
        public async Task DeleteList_WritesAuditWithOwnerAndName()
        {
            var list = GivenList();
            AdminAuditEntry? entry = null;
            _repository.Setup(r => r.AddAuditEntryAsync(It.IsAny<AdminAuditEntry>())).Callback<AdminAuditEntry>(e => entry = e);

            await _service.DeleteListAsync(list.Id, ActingAdminId);

            _repository.Verify(r => r.DeleteListAsync(list.Id), Times.Once);
            entry.Should().NotBeNull();
            entry!.Action.Should().Be(AdminAuditActions.DeleteList);
            entry.TargetUserId.Should().Be("owner-1");
            entry.Details.Should().Be("My list");
            entry.ActorUserId.Should().Be(ActingAdminId);
        }

        [Fact]
        public async Task DeleteList_Missing_ThrowsNotFound()
        {
            var act = () => _service.DeleteListAsync(Guid.NewGuid(), ActingAdminId);

            await act.Should().ThrowAsync<NotFoundException>();
            _repository.Verify(r => r.DeleteListAsync(It.IsAny<Guid>()), Times.Never);
        }

        [Fact]
        public async Task DeleteList_DefaultList_IsAllowed()
        {
            var list = GivenList("Want to Play", isDefault: true);

            await _service.DeleteListAsync(list.Id, ActingAdminId);

            _repository.Verify(r => r.DeleteListAsync(list.Id), Times.Once);
        }

        [Fact]
        public async Task DismissReports_WritesAuditWithCount()
        {
            var list = GivenList();
            _repository.Setup(r => r.ResolveOpenReportsAsync(list.Id)).ReturnsAsync(3);
            AdminAuditEntry? entry = null;
            _repository.Setup(r => r.AddAuditEntryAsync(It.IsAny<AdminAuditEntry>())).Callback<AdminAuditEntry>(e => entry = e);

            await _service.DismissListReportsAsync(list.Id, ActingAdminId);

            entry!.Action.Should().Be(AdminAuditActions.DismissListReports);
            entry.Details.Should().Be("My list (3 reports)");
        }

        [Fact]
        public async Task DismissReports_NothingOpen_WritesNoAudit()
        {
            var list = GivenList();
            _repository.Setup(r => r.ResolveOpenReportsAsync(list.Id)).ReturnsAsync(0);

            await _service.DismissListReportsAsync(list.Id, ActingAdminId);

            _repository.Verify(r => r.AddAuditEntryAsync(It.IsAny<AdminAuditEntry>()), Times.Never);
        }

        [Fact]
        public async Task DismissReports_Missing_ThrowsNotFound()
        {
            var act = () => _service.DismissListReportsAsync(Guid.NewGuid(), ActingAdminId);

            await act.Should().ThrowAsync<NotFoundException>();
        }

        [Fact]
        public async Task ClearListFlag_WritesAuditWithTheReason()
        {
            var list = GivenList();
            list.ModerationFlag = "name: hate";
            _repository.Setup(r => r.ClearModerationFlagAsync(list.Id)).ReturnsAsync(true);
            AdminAuditEntry? entry = null;
            _repository.Setup(r => r.AddAuditEntryAsync(It.IsAny<AdminAuditEntry>())).Callback<AdminAuditEntry>(e => entry = e);

            await _service.ClearListFlagAsync(list.Id, ActingAdminId);

            entry!.Action.Should().Be(AdminAuditActions.ClearListFlag);
            entry.Details.Should().Be("My list (name: hate)");
        }

        [Fact]
        public async Task ClearListFlag_NotFlagged_WritesNoAudit()
        {
            var list = GivenList();
            _repository.Setup(r => r.ClearModerationFlagAsync(list.Id)).ReturnsAsync(false);

            await _service.ClearListFlagAsync(list.Id, ActingAdminId);

            _repository.Verify(r => r.AddAuditEntryAsync(It.IsAny<AdminAuditEntry>()), Times.Never);
        }
    }
}
