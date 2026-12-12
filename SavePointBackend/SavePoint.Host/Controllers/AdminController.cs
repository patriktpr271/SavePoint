using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SavePoint.Host.Configuration;
using SavePoint.BusinessLogic.Services.Interfaces;
using SavePoint.Common.Dtos.Admin;

namespace SavePoint.Host.Controllers
{
    /// <summary>
    /// Endpoints behind the admin area of the frontend (/admin).
    /// </summary>
    [ApiController]
    [Route("api/admin")]
    [Authorize(Policy = IdentityConfiguration.AdminPolicy)]
    public class AdminController : ControllerBase
    {
        private readonly IAdminService _adminService;

        public AdminController(IAdminService adminService)
        {
            _adminService = adminService;
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        [HttpGet("overview")]
        public async Task<ActionResult<AdminOverviewDto>> GetOverview() =>
            Ok(await _adminService.GetOverviewAsync());

        [HttpGet("users")]
        public async Task<ActionResult<AdminUserPageDto>> GetUsers([FromQuery] AdminUserQuery query) =>
            Ok(await _adminService.GetUsersAsync(query));

        [HttpPut("users/{userId}/admin")]
        public async Task<ActionResult<AdminUserDto>> SetAdmin(string userId, [FromBody] SetAdminDto dto) =>
            Ok(await _adminService.SetAdminAsync(userId, dto.IsAdmin, CurrentUserId));

        [HttpPost("users/{userId}/suspend")]
        public async Task<ActionResult<AdminUserDto>> Suspend(string userId) =>
            Ok(await _adminService.SuspendAsync(userId, CurrentUserId));

        [HttpPost("users/{userId}/restore")]
        public async Task<ActionResult<AdminUserDto>> Restore(string userId) =>
            Ok(await _adminService.RestoreAsync(userId, CurrentUserId));

        [HttpGet("audit")]
        public async Task<ActionResult<AdminAuditPageDto>> GetAuditLog([FromQuery] int page = 1, [FromQuery] int pageSize = 50) =>
            Ok(await _adminService.GetAuditLogAsync(page, pageSize));

        [HttpDelete("users/{userId}")]
        public async Task<IActionResult> Delete(string userId)
        {
            await _adminService.DeleteAsync(userId, CurrentUserId);
            return NoContent();
        }

        [HttpGet("lists/reported")]
        public async Task<ActionResult<AdminListPageDto>> GetReportedLists([FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
            Ok(await _adminService.GetReportedListsAsync(page, pageSize));

        [HttpGet("lists/flagged")]
        public async Task<ActionResult<AdminListPageDto>> GetFlaggedLists([FromQuery] int page = 1, [FromQuery] int pageSize = 25) =>
            Ok(await _adminService.GetFlaggedListsAsync(page, pageSize));

        [HttpPost("lists/{id:guid}/clear-flag")]
        public async Task<IActionResult> ClearListFlag(Guid id)
        {
            await _adminService.ClearListFlagAsync(id, CurrentUserId);
            return NoContent();
        }

        [HttpGet("lists")]
        public async Task<ActionResult<AdminListPageDto>> GetLists([FromQuery] AdminListQuery query) =>
            Ok(await _adminService.GetListsAsync(query));

        [HttpGet("lists/{id:guid}/reports")]
        public async Task<ActionResult<List<AdminListReportDto>>> GetListReports(Guid id) =>
            Ok(await _adminService.GetListReportsAsync(id));

        [HttpDelete("lists/{id:guid}")]
        public async Task<IActionResult> DeleteList(Guid id)
        {
            await _adminService.DeleteListAsync(id, CurrentUserId);
            return NoContent();
        }

        [HttpPost("lists/{id:guid}/dismiss-reports")]
        public async Task<IActionResult> DismissListReports(Guid id)
        {
            await _adminService.DismissListReportsAsync(id, CurrentUserId);
            return NoContent();
        }
    }
}
