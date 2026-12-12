# List moderation: design

Date: 2026-12-06 · Branch: `feature/homeserver`

## Intent

Users can create public game lists with a free-text name (100 chars) and
description (500 chars). Nothing stops someone from putting offensive text in
them, and an admin currently has no way to see or remove another person's list.
This feature lets **users report** a list, which puts it in front of admins, and
gives **admins a Lists page** where they can work through reports and browse all
lists, deleting the bad ones.

## Goals

- A signed-in user can report someone else's public list, with a reason.
- Admins see how many reports are open without having to go looking.
- Admins have a queue of reported lists, worst first, and can delete the list or
  dismiss the reports.
- Admins can browse and search every list (public and private, custom and
  built-in) and delete any of them from there too.
- Every moderation action lands in the existing admin audit log.

## Non-goals

- No automatic word filter / blocklist (considered, deferred: high upkeep and
  false positives; it could feed the same queue later).
- No "hide" or "lock as private" action. Delete or dismiss only.
- Admins don't edit other people's lists.
- No notification to the list owner or the reporter.
- No moderation of reviews (separate feature if wanted).

## Anti-goals

- Reporting must not become a way to harass: one user can't flood one list with
  reports, and nothing happens to a list automatically just because it was
  reported.
- Nothing happens to a reported list automatically; only an admin's action
  removes anything.

## Approaches considered

- **A. Reports + admin Lists page, delete or dismiss** — *chosen.* Smallest
  thing that does the job; fits the existing admin area and audit log.
- **B. A plus "make private".** Cheap since lists already have `IsPublic`, but the
  owner can flip it straight back; making it stick needs a "locked by admin" flag
  respected by every list query. Not worth it now.
- **C. A plus automatic word filter.** Flags lists from a blocklist into the same
  queue. Dropped for now: blocklists are language-specific, need upkeep and catch
  innocent substrings.

## Design

### Data

New entity `ListReport` (in `SavePoint.Entities/Lists/`), table `ListReports`:

| Field | Type | Notes |
|---|---|---|
| Id | Guid | BaseEntity |
| UserListId | Guid | FK → UserList, **cascade** (deleting the list removes its reports) |
| ReporterUserId | string | FK → ApplicationUser, **NoAction** (same reason as votes: avoid multiple cascade paths) |
| Reason | string(30) | one of `Offensive`, `Spam`, `Other` |
| Note | string(300)? | optional free text |
| CreatedAt | DateTime | UTC |
| ResolvedAt | DateTime? | null = open |

- Unique index on `(UserListId, ReporterUserId)` — one report per user per list,
  ever. Re-reporting after a dismissal is not allowed (prevents re-flooding a list
  an admin already cleared). Reporting again while one exists returns a friendly
  "You've already reported this list" (409).
- Index on `ResolvedAt` (or `(ResolvedAt, UserListId)`) for the queue.
- Because the reporter FK is NoAction, `AdminService.DeleteAsync` (user delete)
  must remove that user's reports first, as it already does for votes
  (`RemoveVotesByUserAsync`). `AccountCleanupJob` also deletes users (unconfirmed
  ones). They normally can't sign in, but can have reported or voted if email
  confirmation was switched on later, so the job clears votes and reports first
  too; otherwise one such account would make every run fail at it.
- EF migration `ListReports`.

### Reporting (user side)

- `POST /api/list/{id}/report` — `[Authorize]`, body `{ reason, note? }`.
  Rules: list exists; list is public; reporter is
  not the owner; reason is one of the three values; note ≤ 300 chars. Falls under
  the existing per-user write rate limit.
- Response 204. Frontend shows "Thanks, an admin will take a look."
- Frontend: a "Report" action on `ListDetailPage` shown only to signed-in users
  viewing someone else's public list (built-in lists included). Opens a small dialog: three reason
  options, optional note, Send. If already reported, the button shows
  "Reported" disabled — so `GET /api/list/{id}` returns
  `currentUserHasReported: bool` on the list DTO (only when signed in).
- Signed-out users: the button is hidden (no sign-in prompt needed).

### Admin side

All under the existing `api/admin` controller (admin policy):

- `GET /api/admin/lists/reported?page&pageSize` — lists with ≥1 open report,
  sorted by open report count desc, then newest report. Each row: list id, name,
  description, owner username, public flag, game count, open report count,
  reason breakdown (counts per reason), latest report time.
- `GET /api/admin/lists/{id}/reports` — the open reports on one list: reason,
  note, reporter username, time. Used when an admin expands a row.
- `GET /api/admin/lists?search&visibility&page&pageSize` — all lists, search on
  name, description and owner username; `visibility` = `all|public|private`.
  Built-in lists included (their description is user-written and can be made
  public), marked as built-in. Each row: same shape as above, open report count may be 0.
- `DELETE /api/admin/lists/{id}` — deletes any list, built-in ones included
  (items, votes, reports cascade). Audit `DeleteList`. Deleting a built-in list is
  safe: `UserListService.EnsureDefaultListAsync` recreates it, empty and with no
  description, the next time the owner needs it. The confirm dialog says so
  ("…their Want to play list will be emptied").
- `POST /api/admin/lists/{id}/dismiss-reports` — sets `ResolvedAt` on all open
  reports of the list. Audit `DismissListReports`. 204.
- `AdminOverviewDto` gains `OpenReportCount` (number of lists with open reports).

Audit entries: two new constants in `AdminAuditActions`: `DeleteList`,
`DismissListReports`. Target user = list owner. `Details` = the list name (copied,
since the list is gone after delete) and, for dismiss, how many reports were
dismissed.

Code goes in the existing admin layering: `IAdminService` / `AdminService`,
`IAdminRepository` / `AdminRepository`, DTOs in `AdminDtos.cs`. Reporting goes
through `IUserListService` / `UserListRepository` (or a small
`ListReportRepository`, builder's call).

### Admin UI

New route `/admin/lists`, page `AdminListsPage.tsx`, linked in `AdminLayout`
nav as **Lists**, with a count badge when open reports > 0. Overview page shows
the open-report count as a stat linking to the page.

```
Lists                                   [ Reported (3) ] [ All lists ]
──────────────────────────────────────────────────────────────────────
 Name / owner              Reports         Games  Visibility
 "best games lol ****"     4  offensive×3  12     Public    [Delete] [Dismiss]
   by kovacs_b               spam×1
   ▸ show reports
 ...
```

- Expanding a row shows each report (reason, note, reporter, when).
- Delete asks for confirmation ("Delete "<name>" by <owner>? This can't be
  undone.").
- "All lists" tab: search box + visibility filter, paged table, Delete only,
  report count column.
- Follows the existing admin pages' look and the project's "not AI-looking"
  direction — reuse the Users page table styling rather than inventing new UI.

## Testing

- Business logic unit tests: report rules (own list, private, duplicate,
  bad reason), deleting a built-in list then re-ensuring it recreates it, dismiss only touches open reports,
  audit written.
- Integration tests: report endpoint auth + 409 on duplicate; admin endpoints
  require admin; deleting a list removes its reports; deleting a user who has
  filed reports works.

- A reported list stays in the queue even if its owner later makes it private
  (decided during review).

## Left to the builder

- Repository split (reports inside `UserListRepository` vs. own repository).
- Exact DTO names and pagination defaults (follow `AdminUserPageDto`).
- Exact wording of UI copy, within the above.
