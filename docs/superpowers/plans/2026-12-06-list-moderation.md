# List Moderation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Users can report public lists; admins get a Lists page with a reported-lists queue and a browse-all view, and can delete a list or dismiss its reports.

**Architecture:** New `ListReport` entity/table with its own repository. Reporting goes through `UserListService` + `ListController`. Admin side extends the existing `AdminService` / `AdminRepository` / `AdminController` stack and the audit log. Frontend adds a report dialog on `ListDetailPage` and an `AdminListsPage` under `/admin/lists`.

**Tech Stack:** ASP.NET Core 10, EF Core (PostgreSQL; SQLite in integration tests), xUnit + Moq + FluentAssertions; React + TypeScript + Vite, vitest.

**Spec:** `docs/superpowers/specs/2026-12-06-list-moderation-design.md`

## Global Constraints

- Report reasons, exactly: `Offensive`, `Spam`, `Other`. Note optional, max 300 chars. Reason column max 30 chars.
- One report per (list, reporter), ever — unique index; duplicate → `ConflictException` (409), message "You've already reported this list."
- Can't report: own list (`ForbiddenException`), private list (`ForbiddenException`), missing list (`NotFoundException`). Built-in (default) lists **can** be reported.
- `ListReports.UserListId` → cascade on list delete. `ListReports.ReporterUserId` → `DeleteBehavior.NoAction`.
- Admin delete works on any list, built-in included. No admin edit, no "make private".
- New audit actions: `DeleteList`, `DismissListReports`. Target user = list owner; `Details` = list name (dismiss: `"<name> (<n> reports)"`).
- Admin page sizes follow `AdminUserQuery`: default 25, clamp 1..`MaxPageSize` already in `AdminRepository`.
- UI must reuse existing admin page styling (Users page table, tab classes) — no new visual language (see project memory "avoid AI-looking design").
- Backend commands run from `SavePointBackend/`; frontend from `SavePointFrontend/`.

## Review Focus

1. A list with reports gets deleted by its owner (normal delete, not admin) → reports cascade, queue doesn't show a ghost row. Test in Task 1.
2. A user who filed reports is deleted by an admin → no FK error. Test in Task 3.
3. Same report submitted twice quickly (double-click) → second returns 409, not 500 (unique index violation must be mapped). Test in Task 2.
4. Dismissing then a *new* reporter reporting → list reappears in the queue with count 1 (old dismissed reports not counted). Test in Task 3.
5. Report note with only whitespace / reason in wrong case (`offensive`) → note stored as null; reason rejected with 400 unless exact match. Test in Task 2.

---

### Task 1: ListReport entity, table and repository

**Files:**
- Create: `SavePoint.Entities/Lists/ListReport.cs`
- Modify: `SavePoint.DAL/Contexts/ApplicationDbContext.cs` (DbSet + config next to `UserListVote` config)
- Create: `SavePoint.DAL/Repositories.Interfaces/IListReportRepository.cs`, `SavePoint.DAL/Repositories/ListReportRepository.cs`
- Modify: `SavePoint.Host/Configuration/RepositoryConfiguration.cs` (register scoped)
- Create: migration `ListReports` in `SavePoint.DAL/Migrations/`
- Test: `SavePoint.IntegrationTests/Database/ListReportRepositoryTests.cs`

**Interfaces:**
- Produces:
  - `class ListReport : BaseEntity { Guid UserListId; UserList UserList; string ReporterUserId; ApplicationUser Reporter; string Reason; string? Note; DateTime? ResolvedAt; }` (CreatedAt from BaseEntity)
  - `static class ListReportReasons { const string Offensive="Offensive", Spam="Spam", Other="Other"; static readonly IReadOnlySet<string> All; }` (same file)
  - `UserList.Reports` navigation (`ICollection<ListReport>`)
  - `DbSet<ListReport> ListReports`
  - `IListReportRepository`:
    - `Task<bool> ExistsAsync(Guid listId, string reporterUserId)`
    - `Task AddAsync(ListReport report)` — throws `ConflictException("You've already reported this list.")` when the unique index is violated (catch `DbUpdateException`).

- [ ] **Step 1: Write failing tests** in `ListReportRepositoryTests` (pattern: `PsnLibraryRepositoryTests`, `IClassFixture<WebApplicationFixture>`, seed users/lists directly through `ApplicationDbContext`):
  - `Add_ThenExists_IsTrue`
  - `Add_SameReporterTwice_ThrowsConflict` — `await act.Should().ThrowAsync<ConflictException>()`
  - `DeletingList_RemovesItsReports` — remove the `UserList` via context, `context.ListReports.Count(r => r.UserListId == id).Should().Be(0)`
- [ ] **Step 2:** `dotnet test SavePoint.IntegrationTests --filter ListReportRepositoryTests` → fails to compile.
- [ ] **Step 3:** Add entity, config (unique index `(UserListId, ReporterUserId)`, index `(ResolvedAt, UserListId)`, FKs per Global Constraints, `Reason` max 30 required, `Note` max 300), repository, DI. Then `dotnet ef migrations add ListReports -p SavePoint.DAL -s SavePoint.Host`.
- [ ] **Step 4:** Rerun the filter → PASS. Run `dotnet build` for the solution → no errors.
- [ ] **Step 5: Commit** — `List moderation: report table and repository`

---

### Task 2: Users can report a list

**Files:**
- Modify: `SavePoint.Common/Dtos/Lists/UserListDto.cs` (add `bool CurrentUserHasReported`)
- Create: `SavePoint.Common/Dtos/Lists/ReportListDto.cs` — `{ [Required] string Reason; [StringLength(300)] string? Note }`
- Modify: `SavePoint.BusinessLogic/Services.Interfaces/IUserListService.cs`, `SavePoint.BusinessLogic/Services/UserListService.cs` (constructor gains `IListReportRepository`)
- Modify: `SavePoint.Host/Controllers/ListController.cs`
- Test: `SavePoint.Tests/Services/UserListServiceReportTests.cs`; `SavePoint.IntegrationTests/Api/SecurityTests.cs` (one API test)

**Interfaces:**
- Consumes: `IListReportRepository`, `ListReportReasons` (Task 1)
- Produces:
  - `Task ReportListAsync(Guid listId, ReportListDto dto, string reporterUserId)` on `IUserListService`
  - `POST /api/list/{id:guid}/report` → 204, `[Authorize]`
  - `UserListDto.CurrentUserHasReported` (JSON `currentUserHasReported`), set in `GetListByIdAsync` and `GetListWithGamesAsync` when signed in

- [ ] **Step 1: Failing unit tests** (Moq `IUserListRepository`, `IGameRepository`, `IListReportRepository`):
  - `Report_OwnList_ThrowsForbidden`
  - `Report_PrivateList_ThrowsForbidden`
  - `Report_MissingList_ThrowsNotFound`
  - `Report_UnknownReason_ThrowsBusinessException` — reasons `"offensive"` and `"Rude"` both rejected (status 400)
  - `Report_DefaultPublicList_IsSaved` — `IsDefault = true` list, `AddAsync` called once
  - `Report_WhitespaceNote_IsStoredAsNull` — captured `ListReport.Note.Should().BeNull()`; a non-blank note is trimmed
  - `GetList_WhenReportedByCurrentUser_SetsFlag` — `ExistsAsync` returns true → `dto.CurrentUserHasReported.Should().BeTrue()`
- [ ] **Step 2:** `dotnet test SavePoint.Tests --filter UserListServiceReportTests` → FAIL (compile).
- [ ] **Step 3:** Implement `ReportListAsync` (checks in order: exists → public → not owner → reason in `ListReportReasons.All` → `ExistsAsync` short-circuit to `ConflictException` → `AddAsync`). Add controller action using `GetCurrentUserIdAsync()`; it inherits the existing per-user write rate limit the same way the vote endpoint does. Fix existing `UserListService` constructor call sites in tests.
- [ ] **Step 4:** API test in `SecurityTests`: `ReportList_SignedOut_IsUnauthorized` — `POST /api/list/{Guid.NewGuid()}/report` → 401.
- [ ] **Step 5:** `dotnet test` (both test projects) → PASS.
- [ ] **Step 6: Commit** — `List moderation: report endpoint`

---

### Task 3: Admin moderation backend

**Files:**
- Modify: `SavePoint.Common/Dtos/Admin/AdminDtos.cs`
- Modify: `SavePoint.Entities/Admin/AdminAuditEntry.cs` (`AdminAuditActions`)
- Modify: `SavePoint.DAL/Repositories.Interfaces/IAdminRepository.cs`, `SavePoint.DAL/Repositories/AdminRepository.cs`
- Modify: `SavePoint.BusinessLogic/Services.Interfaces/IAdminService.cs`, `SavePoint.BusinessLogic/Services/AdminService.cs`
- Modify: `SavePoint.Host/Controllers/AdminController.cs`
- Test: `SavePoint.Tests/Services/AdminServiceTests.cs`; `SavePoint.IntegrationTests/Database/AdminListQueriesTests.cs`

**Interfaces:**
- Consumes: `ListReport`, `DbSet<ListReport>` (Task 1)
- Produces (DTOs):
  - `AdminListDto { Guid Id; string Name; string Description; string OwnerId; string OwnerUserName; bool IsPublic; bool IsDefault; int GameCount; int OpenReportCount; Dictionary<string,int> OpenReportsByReason; DateTime? LatestReportAt; }`
  - `AdminListPageDto` — same paging shape as `AdminUserPageDto` with `List<AdminListDto> Items`
  - `AdminListQuery { string? Search; string Visibility = "all"; int Page = 1; int PageSize = 25; }` (`all|public|private`)
  - `AdminListReportDto { Guid Id; string Reason; string? Note; string ReporterUserName; DateTime CreatedAt; }`
  - `AdminOverviewDto.OpenReportCount` (lists with ≥1 open report)
- Produces (repository):
  - `Task<AdminListPageDto> GetReportedListsAsync(int page, int pageSize)` — only lists with open reports; order by open count desc, then `LatestReportAt` desc
  - `Task<AdminListPageDto> GetListsAsync(AdminListQuery query)` — all lists incl. default; search (case-insensitive, `ILike`-safe via `ToLower().Contains`) on name, description, owner username; order by `CreatedAt` desc
  - `Task<List<AdminListReportDto>> GetOpenReportsAsync(Guid listId)` — newest first
  - `Task<UserList?> GetListWithOwnerAsync(Guid listId)`
  - `Task DeleteListAsync(Guid listId)`
  - `Task<int> ResolveOpenReportsAsync(Guid listId)` — sets `ResolvedAt = UtcNow`, returns count
  - `Task RemoveReportsByUserAsync(string userId)`
- Produces (service, all take `actingUserId` where they write):
  - `GetReportedListsAsync(int page, int pageSize)`, `GetListsAsync(AdminListQuery)`, `GetListReportsAsync(Guid listId)`
  - `Task DeleteListAsync(Guid listId, string actingUserId)` — NotFound if missing; audit `DeleteList`
  - `Task DismissListReportsAsync(Guid listId, string actingUserId)` — NotFound if missing; no audit row when 0 reports resolved
  - `DeleteAsync(user)` now calls `RemoveReportsByUserAsync` before `_userManager.DeleteAsync`
- Produces (routes on `AdminController`): `GET lists/reported?page&pageSize`, `GET lists` (`[FromQuery] AdminListQuery`), `GET lists/{id:guid}/reports`, `DELETE lists/{id:guid}` → 204, `POST lists/{id:guid}/dismiss-reports` → 204

- [ ] **Step 1: Failing service tests** (extend `AdminServiceTests`):
  - `DeleteList_WritesAuditWithOwnerAndName` — `AddAuditEntryAsync` called with `Action == AdminAuditActions.DeleteList`, `TargetUserId == ownerId`, `Details == "My list"`
  - `DeleteList_Missing_ThrowsNotFound`
  - `DeleteList_DefaultList_IsAllowed`
  - `DismissReports_NothingOpen_WritesNoAudit`
  - `DeleteUser_RemovesTheirReportsBeforeDeleting` — Moq `MockSequence` or callback order: `RemoveReportsByUserAsync` before `DeleteAsync`
- [ ] **Step 2: Failing query tests** in `AdminListQueriesTests` (SQLite fixture, seed directly):
  - `Reported_OrdersByOpenCount_AndExcludesDismissed` — list A 3 open, list B 1 open, list C only resolved → `[A, B]`; `OpenReportsByReason["Offensive"]` correct
  - `Reported_AfterDismissThenNewReport_CountsOnlyNew` — 2 resolved + 1 new → count 1
  - `Lists_VisibilityPrivate_ReturnsOnlyPrivate_AndIncludesDefaults`
  - `Lists_Search_MatchesOwnerUserName`
  - `DeletingReporterAfterRemoveReports_Succeeds` — `RemoveReportsByUserAsync` then `UserManager.DeleteAsync` → succeeded
  - `Overview_OpenReportCount_CountsLists_NotReports`
- [ ] **Step 3:** Run both filters → FAIL.
- [ ] **Step 4:** Implement DTOs, audit constants, repository, service, controller.
- [ ] **Step 5:** `dotnet test` (all) → PASS.
- [ ] **Step 6: Commit** — `List moderation: admin endpoints`

---

### Task 4: Report button on the list page

**Files:**
- Modify: `SavePointFrontend/src/interfaces/types.ts` (`UserListDto.currentUserHasReported?: boolean`)
- Create: `SavePointFrontend/src/components/ReportListDialog.tsx`
- Modify: `SavePointFrontend/src/pages/ListDetailPage.tsx`

**Interfaces:**
- Consumes: `POST /api/List/{id}/report` body `{ reason, note }` (Task 2)
- Produces: `<ReportListDialog listId={string} open onClose onReported />`

- [ ] **Step 1:** Show a "Report" button only when signed in, the viewer isn't the owner and `list.isPublic`. If `currentUserHasReported`, show disabled "Reported".
- [ ] **Step 2:** Dialog: three radio options (Offensive / Spam / Other), optional textarea (maxLength 300), Send + Cancel. On 204 → close, show "Thanks, an admin will take a look.", refetch list. On 409 → treat as reported. Other errors → inline message, dialog stays open.
- [ ] **Step 3:** `npm run build` and `npm run lint` → no errors.
- [ ] **Step 4: Verify in the app** (preview): as user B, report user A's public list; button turns "Reported" after reload; network shows 204.
- [ ] **Step 5: Commit** — `List moderation: report button`

---

### Task 5: Admin Lists page

**Files:**
- Modify: `SavePointFrontend/src/lib/adminApi.ts` (types + methods)
- Create: `SavePointFrontend/src/pages/admin/AdminListsPage.tsx`
- Modify: `SavePointFrontend/src/pages/admin/AdminLayout.tsx` (Lists tab + badge), `AdminOverviewPage.tsx` (open-reports stat linking to `/admin/lists`), `SavePointFrontend/src/App.tsx` (route `lists`)
- Test: `SavePointFrontend/src/lib/adminApi.test.ts` (pattern: `psnApi.test.ts`)

**Interfaces:**
- Consumes: routes and DTOs from Task 3
- Produces on `adminApi`: `reportedLists(page)`, `lists(query)`, `listReports(id)`, `deleteList(id)`, `dismissListReports(id)`

- [ ] **Step 1: Failing test** `adminApi.test.ts`: `lists()` builds `/api/admin/lists?search=x&visibility=private&page=2&pageSize=25`; `deleteList(id)` sends `DELETE` to `/api/admin/lists/{id}`.
- [ ] **Step 2:** `npx vitest run src/lib/adminApi.test.ts` → FAIL; implement; → PASS.
- [ ] **Step 3:** Build the page with two tabs, **Reported (n)** and **All lists**, reusing `AdminUsersPage` table/paging markup. Reported rows: name + "by owner", built-in tag when `isDefault`, open count with reason breakdown (`offensive×3 spam×1`), games, visibility, Delete + Dismiss, expandable "show reports" (lazy `listReports`). All-lists tab: search box, visibility select, Delete only, report count column.
- [ ] **Step 4:** Delete confirm copy: `Delete "<name>" by <owner>? This can't be undone.`; for built-in lists append ` Their <name> list will come back empty.` After delete/dismiss, refetch the tab and the layout badge.
- [ ] **Step 5:** Badge in `AdminLayout` from `overview.openReportCount`, hidden when 0.
- [ ] **Step 6:** `npm run build`, `npm run lint`, `npx vitest run` → all pass.
- [ ] **Step 7: Verify in the app:** with the report from Task 4, admin (2FA sign-in) sees badge 1, row in Reported; Dismiss empties queue and writes an audit row; report again from another user, Delete removes the list and the Audit page shows `DeleteList`.
- [ ] **Step 8: Commit** — `List moderation: admin Lists page`
