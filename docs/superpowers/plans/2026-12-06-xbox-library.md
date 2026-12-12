# Xbox Library Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An `/xbox` tab where a signed-in player links a gamertag, gets their Xbox title history imported and matched to the catalogue, and sees live achievements per game, within OpenXBL's free tier.

**Architecture:** Mirrors the PlayStation feature file for file: a typed `XboxClient` (OpenXBL) behind `IXboxClient` with a site-wide `XboxRequestBudget`, `XboxLibraryGame` rows imported by a Hangfire job through `XboxLibraryRepository` (execution-strategy transaction + XUID guard), matching by IGDB store id then exact name, a missing-games job reusing the shared IGDB import helper, `XboxController` under `api/xbox`, and a React page plus details-window section.

**Tech Stack:** ASP.NET Core net10.0, EF Core (PostgreSQL prod, SQLite tests), Hangfire, xUnit + Moq + FluentAssertions, React/TS + Tailwind/daisyUI, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-06-xbox-library-design.md`

## Global Constraints

- OpenXBL base `https://api.xbl.io`, header `X-Authorization: <key>`; free tier 150 requests/hour site-wide; 429 over the limit; `X-RateLimit-Remaining` header.
- Config chain: `.env` `OPENXBL_API_KEY` → compose `Xbox__ApiKey=${OPENXBL_API_KEY}` → `XboxOptions.ApiKey`. The key is never logged, printed, committed or put in fixtures.
- Budget reserve: imports run only while more than **40** requests remain; link and achievement views may use the last 40.
- Import throttle: once per **10 minutes** per user, shared by link and Refresh, not bypassable.
- Achievements cache: **10 minutes** per user and title.
- Platform names: `XboxSeries` → "Xbox Series X|S", `XboxOne` → "Xbox One", `Xbox360` → "Xbox 360", `PC`/`Win32` → "PC"; unknown dropped.
- Privacy hint copy: allow "Others can see your game and app history" in Xbox privacy settings.
- Every hand-started transaction runs inside `Database.CreateExecutionStrategy().ExecuteAsync`.
- Design rules: graphite theme, ink primary buttons, no pills, gradients or emoji, counts as text; Xbox wording (achievements, Gamerscore).
- `dotnet build SavePointBackend.sln -c Release -warnaserror` clean; both backend test projects and `npm test` green before each commit.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; never commit `.env` or `.claude/`.

## Review Focus

1. A gamertag with spaces or mixed case ("Major Nelson") must resolve and be URL-escaped once — tested in Task 2.
2. A redeploy mid-hour: budget is "unknown", so imports wait until a response sets it — tested in Task 2.
3. A title in history with no achievements (0 total) must show "No achievements", not "0%" or a divide-by-zero — tested in Task 3.
4. Unlink while an import is running writes nothing — tested in Task 4.
5. Signed-out visitor on `/xbox` sees the teaser and cannot trigger any `api/xbox` call — tested in Task 8.

---

### Task 1: Verify OpenXBL endpoints and record fixtures

Needs the user's OpenXBL key in the shell environment variable `Xbox__ApiKey` — ask the user to set it; never read or print it.

**Files:**
- Create: `SavePointBackend/SavePoint.Tests/Fixtures/Xbox/profile.json`, `title-history.json`, `achievements.json`, `achievements-private.json` (if obtainable)
- Create: `docs/superpowers/notes/2026-12-06-openxbl-endpoints.md`

- [ ] **Step 1:** With `curl -H "X-Authorization: $Xbox__ApiKey"`, call the candidate endpoints from the spec ("OpenXBL client") for a public profile (e.g. "Major Nelson"): gamertag search, title history, achievements for one title. Do not echo the key; pipe responses through `jq` into the fixture files.
- [ ] **Step 2:** In the notes file record: working paths, whether history is paged (and its continuation field), the fields for titleId, name, image, devices, achievement summary, last played, any playtime and any store/product id, the achievement fields (name, descriptions, gamerscore, state, unlock time, rarity, secret flag), image hosts (for CSP), and how a private profile answers (status code/body).
- [ ] **Step 3:** Look up IGDB's external game source id for the Microsoft/Xbox store (`external_game_sources` endpoint) and the uid format it stores; record whether the history's product id matches it. Record IGDB platform ids for Xbox, Xbox 360, Xbox One, Xbox Series X|S, PC.
- [ ] **Step 4:** Strip gamertag-identifying data not needed by tests; confirm `git grep -n "$Xbox__ApiKey"` finds nothing. Commit fixtures + notes.

Later tasks use the paths and field names recorded here; where the notes differ from this plan's names, the notes win.

### Task 2: XboxClient, options and request budget

**Files:**
- Create: `SavePointBackend/SavePoint.Host/Services/Xbox/XboxClient.cs` (also `XboxOptions`, `XboxRequestBudget`)
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services.Interfaces/IXboxClient.cs` (records below)
- Modify: `SavePoint.Host/Configuration/ExternalServicesConfiguration.cs`, `appsettings.json` (`"Xbox": { "ApiKey": "" }`), `.env.example`, `docker-compose.yml` (`Xbox__ApiKey=${OPENXBL_API_KEY}`)
- Test: `SavePointBackend/SavePoint.Tests/Xbox/XboxClientTests.cs`, `XboxRequestBudgetTests.cs`

**Interfaces — Produces:**
- `enum XboxStatus { Ok, NotFound, Private, RateLimited, Unavailable, Busy }`, `record XboxResult<T>(XboxStatus Status, T? Value)`
- `record XboxProfile(string Xuid, string Gamertag, string? AvatarUrl, int Gamerscore)`
- `record XboxTitle(string TitleId, string Name, string? ImageUrl, IReadOnlyList<string> Platforms, int EarnedAchievements, int TotalAchievements, int EarnedGamerscore, int TotalGamerscore, int ProgressPercent, DateTime? LastPlayedAt, int? PlaytimeMinutes, string? StoreProductId)`
- `record XboxAchievement(string Id, string Name, string? Description, int Gamerscore, bool Unlocked, DateTime? UnlockedAt, double? RarityPercent, bool Secret)`
- `interface IXboxClient { bool Available; Task<XboxResult<XboxProfile>> FindProfileAsync(string gamertag, CancellationToken ct = default); Task<XboxResult<IReadOnlyList<XboxTitle>>> GetTitleHistoryAsync(string xuid, bool forImport, CancellationToken ct = default); Task<XboxResult<IReadOnlyList<XboxAchievement>>> GetAchievementsAsync(string xuid, string titleId, CancellationToken ct = default); }`
- `XboxRequestBudget` (singleton): `bool CanSpend(bool forImport)`, `void Record(int? remainingHeader)`, `TimeSpan UntilReset`, `const int ImportReserve = 40`, `const int HourlyLimit = 150`.
- `static class XboxPlatforms { IReadOnlyList<string> FromDevices(IEnumerable<string> devices) }` (in `SavePoint.Common/Helpers/XboxPlatforms.cs`).

- [ ] **Step 1: Write failing tests** (fake `HttpMessageHandler` serving Task 1 fixtures):
  - `FindProfile_EscapesGamertagOnce`: request URI for "Major Nelson" contains `Major%20Nelson`, not `%2520`.
  - `FindProfile_ParsesFixture`: xuid, gamertag, gamerscore from `profile.json`.
  - `GetTitleHistory_FollowsPages_AndMapsPlatforms`: two pages → all titles; devices `["XboxSeries","PC","Weird"]` → `["Xbox Series X|S","PC"]`.
  - `GetTitleHistory_ZeroAchievementTitle_HasZeroTotals` (no exception).
  - Status mapping: 404 → `NotFound`; private answer (from notes) → `Private`; 401/403 → `Unavailable` and a log line "OpenXBL key rejected" that does not contain the key; 429 → `RateLimited` and budget at 0.
  - `SendsKeyHeader`: `X-Authorization` set; `Available` false and no request sent when the key is empty.
  - Budget: `Unknown_BlocksImport_AllowsView`; `Record(41)` → import allowed, `Record(40)` → import blocked, view allowed; `Record(0)` → both blocked (`Busy`); header missing → local count from 150 at the top of each hour; reset at the hour restores.
  - `Import_StopsMidPaging_WhenBudgetDrops`: page 1 answers `X-RateLimit-Remaining: 40` → result `Busy`, page 2 never requested.
- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.Tests --filter "FullyQualifiedName~Xbox"` — FAIL (types missing).
- [ ] **Step 3:** Implement. Budget check before every request (`forImport` decides the reserve); `Record` after every response; when blocked return `Busy`. Delay 300 ms between pages.
- [ ] **Step 4:** Run the filter — PASS.
- [ ] **Step 5:** Commit "Xbox: OpenXBL client and request budget".

### Task 3: Entities, migration, repository

**Files:**
- Create: `SavePoint.Entities/Xbox/XboxLibraryGame.cs`, `SavePoint.Entities/Games/GameXboxProduct.cs`
- Modify: `SavePoint.Entities/Users/ApplicationUser.cs`, `SavePoint.Entities/Games/Game.cs` (`ICollection<GameXboxProduct> XboxProducts`), `SavePoint.DAL/Contexts/ApplicationDbContext.cs`
- Create: migration `XboxLibrary` (`dotnet ef migrations add XboxLibrary`)
- Create: `SavePoint.DAL/Repositories.Interfaces/IXboxLibraryRepository.cs`, `SavePoint.DAL/Repositories/XboxLibraryRepository.cs`; register in `RepositoryConfiguration.cs`
- Modify: `IGameRepository`/`GameRepository`: `GetIdsByXboxProductIdsAsync(IEnumerable<string>) → Dictionary<string, Guid>`, `AddXboxProductIdsByExternalIdAsync(IReadOnlyDictionary<long, IReadOnlyCollection<string>>) → int`, `GetXboxIdsByNormalisedNameAsync(IEnumerable<string>) → Dictionary<string, Guid>` (unique matches only, platforms per Global Constraints plus "PC (Microsoft Windows)")
- Test: `SavePoint.IntegrationTests/Database/XboxLibraryRepositoryTests.cs`

Fields exactly as the spec's "Data" section (`XboxXuid` max 20 indexed not unique, `XboxGamertag` max 20, `XboxAvatarUrl`, `XboxGamerscore`, `XboxLastImportAt`, `XboxHistoryVisible`; `XboxLibraryGame` unique (UserId, TitleId), cascade user, SetNull game; `GameXboxProduct` key (GameId, ProductId)).

**Interfaces — Produces (`IXboxLibraryRepository`):** `GetForUserAsync(userId)`, `ReplaceForUserAsync(userId, xuid, IReadOnlyCollection<XboxLibraryGame>) → bool`, `DeleteForUserAsync(userId)`, `GetRowsForGameAsync(userId, gameId)`, `GetLinkAsync(userId) → (string? Xuid, DateTime? LastImportAt)`, `GetStatusAsync(userId) → XboxUserLink?`, `SetLinkAsync(userId, XboxUserLink)`, `ClearLinkAsync(userId)`, `SetImportResultAsync(userId, xuid, DateTime, bool historyVisible) → bool`, `SetGameIdsAsync(userId, IReadOnlyDictionary<Guid, Guid>) → int`. `record XboxUserLink(string Xuid, string Gamertag, string? AvatarUrl, int Gamerscore, DateTime? LastImportAt, bool HistoryVisible)`.

- [ ] **Step 1: Failing tests:** `Replace_UnderRetryingExecutionStrategy_Works` (copy the PSN test's `RetryingStrategy`); `Replace_WithMismatchedXuid_WritesNothing`; `Replace_UpdatesKeepsAndRemovesRowsByTitleId`; `ClearLink_ThenDelete_LeavesNothing`; `SetGameIds_OnlyFillsThisUsersUnmatchedRows`; `GetXboxIdsByNormalisedName_SkipsAmbiguousNames`.
- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.IntegrationTests --filter "FullyQualifiedName~Xbox"` — FAIL.
- [ ] **Step 3:** Implement (replace = PSN pattern: strategy → clear tracker → transaction → XUID-guard `ExecuteUpdate` stamping `XboxLastImportAt` → upsert by TitleId → commit).
- [ ] **Step 4:** Run — PASS. Release build clean (migration compiles).
- [ ] **Step 5:** Commit "Xbox: library tables and repository".

### Task 4: Library service — link, unlink, import, status

**Files:**
- Create: `SavePoint.BusinessLogic/Services.Interfaces/IXboxLibraryService.cs`, `SavePoint.BusinessLogic/Services/XboxLibraryService.cs`, `SavePoint.Common/Dtos/Xbox/XboxDtos.cs`; register in `BusinessServicesConfiguration.cs`
- Test: `SavePoint.Tests/Services/XboxLibraryServiceTests.cs`

**Interfaces — Produces:**
- `enum XboxLinkOutcome { Linked, NotFound, Private, Unavailable, Busy }`
- `IXboxLibraryService`: `GetStatusAsync(userId) → XboxStatusDto`, `LinkAsync(userId, gamertag) → XboxLinkOutcome`, `UnlinkAsync(userId)`, `RequestImportAsync(userId) → bool`, `[Queue("import")][AutomaticRetry(Attempts = 2)][DisplayName("Import Xbox library for a user")] ImportAsync(userId)`, `[Queue("import")][AutomaticRetry(Attempts = 1)][DisplayName("Import a user's missing Xbox games")] ImportMissingGamesAsync(userId)` (body in Task 5), `GetLibraryAsync(userId) → List<XboxLibraryCardDto>`, `GetGameAchievementsAsync(userId, gameId) → XboxGameAchievementsDto` (body in Task 6).
- DTOs: `XboxStatusDto { Available, Linked, Gamertag, AvatarUrl, Gamerscore, LastImportAt, HistoryVisible, ImportAvailable, Importing }`; `XboxLibraryCardDto { GameId?, Name, CoverUrl, Platforms, EarnedAchievements, TotalAchievements, EarnedGamerscore, TotalGamerscore, ProgressPercent, PlaytimeMinutes?, LastPlayedAt? }`.

- [ ] **Step 1: Failing tests:**
  - `Link_UnknownGamertag_NotFound`, `Link_PrivateHistory_Private_AndNothingStored`, `Link_Ok_StoresLink_AndQueuesImport`, `Link_Busy_ReturnsBusy`.
  - `Link_DifferentXuid_DeletesOldLibrary` (PSN rule: set link, then delete rows when the account changed or was null).
  - `RequestImport_TwiceWithin10Minutes_SecondFalse`, `RequestImport_AfterLink_SharesThrottle`.
  - `Import_Busy_ReschedulesAfterReset_WithoutThrowing` (verifies `_jobs.Schedule` with delay ≈ `UntilReset`, no replace).
  - `Import_Unavailable_Throws` (Hangfire retry), `Import_Private_StoresHistoryHiddenAndNoRows`.
  - `Import_AfterUnlink_WritesNothing` (repository returns false → no `SetImportResultAsync`).
  - `Import_ZeroAchievementTitle_CardSaysNoAchievements` via `GetLibraryAsync` (`TotalAchievements == 0`, `ProgressPercent == 0`, no exception).
  - `Import_UnmatchedRows_QueuesMissingGamesJob`.
- [ ] **Step 2:** Run `--filter FullyQualifiedName~XboxLibraryServiceTests` — FAIL.
- [ ] **Step 3:** Implement. Matching at import: store product id → `GetIdsByXboxProductIdsAsync`; unknown ids → `IIGDBImportService.LinkXboxProductIdsAsync` (Task 5) in try/catch; then `GetXboxIdsByNormalisedNameAsync` with `GameNames.Normalise` (Task 5). Cards: catalogue cover when matched, else Xbox image; one card per catalogue game (merge rows: max progress, summed playtime, latest last played).
- [ ] **Step 4:** Run — PASS.
- [ ] **Step 5:** Commit "Xbox: library service".

### Task 5: IGDB lookups and missing-games job

**Files:**
- Rename/generalise: `SavePoint.Common/Helpers/PsnNames.Normalise` → new `GameNames.Normalise` (PsnNames keeps title-id helpers and forwards `Normalise`); `SavePoint.BusinessLogic/Services/Psn/PsnNameMatch.Pick` → `SavePoint.BusinessLogic/Services/NameMatch.Pick` (PsnNameMatch keeps `IgdbPlatformIds` and calls it). Platform-suffix stripping gains "Xbox One", "Xbox Series X|S", "Windows".
- Modify: `IIGDBImportService`/`IGDBImportService`: `LinkXboxProductIdsAsync(IReadOnlyCollection<string>) → int`, `ImportGamesByXboxProductIdsAsync(IReadOnlyCollection<string>) → int`, `ImportXboxGamesByNamesAsync(IReadOnlyCollection<string>) → int` — same shape as the PSN trio, using `ImportOwnedIgdbGamesAsync`, the Xbox source id and platform ids from Task 1 notes.
- Modify: `XboxLibraryService.ImportMissingGamesAsync`.
- Test: `SavePoint.Tests/Services/NameMatchTests.cs` (moved), `XboxLibraryServiceTests.cs`, `PsnNamesTests.cs` still green.

- [ ] **Step 1: Failing tests:** `Normalise_StripsXboxSuffixes` ("Halo Infinite (Xbox Series X|S)" == "Halo Infinite"); `MissingGames_ByProductIdThenByName_MatchesRows`; `MissingGames_AfterUnlink_DoesNothing`; `MissingGames_CapsAt2000Rows`.
- [ ] **Step 2:** Run — FAIL.
- [ ] **Step 3:** Implement (copy the PSN job's flow; rows without a product id go straight to the name step).
- [ ] **Step 4:** Run all backend tests — PASS (PSN tests unchanged).
- [ ] **Step 5:** Commit "Xbox: catalogue matching and missing-games import".

### Task 6: Achievements view and controller

**Files:**
- Modify: `XboxLibraryService.GetGameAchievementsAsync`
- Create: `SavePoint.Host/Controllers/XboxController.cs` (`[Authorize]`, `api/xbox`)
- Test: `SavePoint.Tests/Services/XboxLibraryServiceTests.cs`, `SavePoint.IntegrationTests/Controllers/XboxControllerTests.cs`

**Interfaces — Produces:** `XboxGameAchievementsDto { InLibrary, Titles: List<XboxTitleAchievementsDto> }`, `XboxTitleAchievementsDto { TitleId, Name, Platforms, Hidden, Busy, Achievements: List<XboxAchievementDto> }`, `XboxAchievementDto { Name, Description, Gamerscore, Unlocked, UnlockedAt?, RarityPercent?, Secret }` (secret + locked → Name "Secret achievement", Description null). Routes: `GET api/xbox`, `POST api/xbox/link {gamertag}` (200/404/409/503), `DELETE api/xbox/link`, `POST api/xbox/import` (202 or 429), `GET api/xbox/library`, `GET api/xbox/games/{gameId}`. Link and import use the same rate-limit policy as `api/psn`.

- [ ] **Step 1: Failing tests:** `Achievements_NotLinked_InLibraryFalse_NoClientCall`; `Achievements_CachedFor10Minutes` (second call no client call); `Achievements_PrivateTitle_HiddenTrue`; `Achievements_SecretLocked_IsMasked`; `Achievements_Busy_FlagsTitleBusy`; controller: anonymous → 401 on every route; link outcomes → status codes above.
- [ ] **Step 2:** Run — FAIL.
- [ ] **Step 3:** Implement (cache key `xbox:{userId}:{xuid}:{titleId}`, `IMemoryCache`).
- [ ] **Step 4:** Run both test projects — PASS.
- [ ] **Step 5:** Commit "Xbox: achievements and API".

### Task 7: Frontend API client and library page

**Files:**
- Create: `SavePointFrontend/src/lib/xboxApi.ts` (+ `xboxApi.test.ts`), `SavePointFrontend/src/pages/XboxLibraryPage.tsx` (+ `XboxLibraryPage.test.tsx`)
- Modify: the router (where `/playstation` is registered) and the navbar (add "Xbox" after "PlayStation", visible signed out)

Follow `psnApi.ts` and `PlayStationLibraryPage.tsx`; reuse `BlurredCoversBackdrop`, `SignInToConnect`, the sort control, `formatHours`.

- [ ] **Step 1: Failing tests:** api client maps each endpoint and status (404 → `'not-found'`, 409 → `'private'`, 503 → `'unavailable'`); page states: signed out → teaser + "Sign in to connect" and **no fetch to `/api/xbox`**; unlinked → gamertag form; private → privacy hint text from Global Constraints; importing; linked → header "N games · M in the catalogue", Gamerscore, Refresh; zero-achievement card shows "No achievements"; `?sort=recent|playtime|achievements|name` orders cards; unmatched card is not clickable; status error → "Try again".
- [ ] **Step 2:** Run `npm test -- xbox` in `SavePointFrontend` — FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run `npm test` — PASS; `npx tsc --noEmit` clean (the build does not type-check).
- [ ] **Step 5:** Commit "Xbox: library page".

### Task 8: Achievements section in the details window

**Files:**
- Create: `SavePointFrontend/src/components/XboxAchievementsSection.tsx` (+ test)
- Modify: `SavePointFrontend/src/components/GameDetailsModal.tsx` (render after `PsnTrophiesSection`, only when `nameKnown && user`)

- [ ] **Step 1: Failing tests:** renders nothing when `inLibrary` false; lists achievements with Gamerscore and unlock date; secret locked shows "Secret achievement"; hidden title shows the privacy hint; busy title shows "Xbox is busy, try again in a few minutes"; signed-out modal makes no `/api/xbox` request.
- [ ] **Step 2:** Run — FAIL.
- [ ] **Step 3:** Implement ("Your Xbox achievements" heading; earned/total and Gamerscore as text).
- [ ] **Step 4:** `npm test` and `npx tsc --noEmit` — PASS.
- [ ] **Step 5:** Commit "Xbox: achievements in game details".

### Task 9: Docs, CSP and full verification

**Files:**
- Modify: `docs/homeserver.md` (new §5b: OpenXBL account, `OPENXBL_API_KEY`, compose line, free-tier note, privacy setting, CSP `img-src` hosts from Task 1 notes)
- Modify: CSP header config where the PSN hosts were added (report-only)

- [ ] **Step 1:** Write the docs; add the Xbox image hosts beside the PlayStation ones.
- [ ] **Step 2:** Run `dotnet build SavePointBackend.sln -c Release -warnaserror`, both `dotnet test` projects, `npm test`, `npx tsc --noEmit`, `npm run build` — all clean.
- [ ] **Step 3:** Browser check against the dev server with a mocked `api/xbox` (signed out, unlinked, linked, details window); screenshot.
- [ ] **Step 4:** Commit "Xbox: setup docs and CSP".
