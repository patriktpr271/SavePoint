# PlayStation Library Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A "PlayStation" tab where a signed-in user links a PSN online ID and sees their trophy profile and PlayStation games (trophy %, playtime, recently played), matched to the catalogue, with each game's trophy list in the details window.

**Architecture:** Mirrors the Steam library. A host-side `PsnClient` (hand-written `HttpClient` calls to Sony's unofficial endpoints, one server-side NPSSO) sits behind `IPsnClient` in BusinessLogic. A Hangfire job on the "import" queue stores one `PsnLibraryGame` row per trophy list (or per played title without one) and matches it to the catalogue by PlayStation Store title id, then exact normalised name + PlayStation platform. The tab reads the database; one game's trophies are fetched live and cached.

**Tech Stack:** ASP.NET Core, EF Core (PostgreSQL; SQLite in integration tests), Hangfire, xUnit + Moq + FluentAssertions; React + TypeScript, Tailwind/daisyUI, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-06-playstation-library-design.md`

## Global Constraints

- Users never give SavePoint any Sony secret; only a PSN online ID.
- One server NPSSO: `.env` `PSN_NPSSO` → compose `Psn__Npsso` → `PsnOptions.Npsso`. Never logged, never returned by any endpoint, never in test fixtures (tests use fake handlers only; nothing in CI calls Sony).
- Every PSN failure degrades to a status the UI explains ("PlayStation is unavailable right now", "import isn't set up on this server"), never a 500.
- `ApplicationUser.PsnAccountId` max 32, indexed, **not unique**; `PsnOnlineId` max 16.
- Unique (UserId, NpCommunicationId) where not null on `PsnLibraryGame`; unique (UserId, TitleId) on `PsnLibraryTitle`. Cascade on user; `SetNull` on game.
- Manual import at most once per 10 minutes per user; per-game trophy list cached ~10 minutes per user per trophy list.
- Title-id → trophy-list lookups in batches of ≤5 title ids.
- Matching: exact normalised names only, never fuzzy.
- Migrations backward compatible; CI builds with `-warnaserror` — run `dotnet build SavePointBackend.sln -c Release -warnaserror` before calling a task done.
- UI: graphite theme, ink-coloured primary buttons, no pills, gradients or emoji; text counts instead of coloured trophy badges; no Steam wording on the PlayStation tab.
- Signed-out visitors see both tabs (teaser only); no `api/steam` or `api/psn` call is made for them and both controllers stay `[Authorize]`.
- Not in scope: launching games, friends/presence, adding unmatched games to the catalogue, other platforms.

## Review Focus

1. Online ID typed with surrounding spaces or different case ("  Some_User ") → trimmed; PSN lookup is case-insensitive, stored `PsnOnlineId` is PSN's own spelling. Test in Task 5.
2. Server token expires mid-import (401 after some pages) → the job stops without deleting existing rows and logs "PSN token expired" (no token in the message). Test in Task 5.
3. A catalogue game is deleted after matching → row survives with `GameId = null` and shows as unmatched. Test in Task 1.
4. User unlinks while an import job is queued or running → job sees the account isn't linked (or a different account id) and writes nothing. Test in Task 5.
5. PS3/Vita trophy lists (no title id) and PS4/PS5 played titles without a trophy list both become rows; same title returned twice across pages doesn't create duplicates. Test in Task 4.

---

## File Structure

Backend (`SavePointBackend/`):
- `SavePoint.Entities/Psn/PsnLibraryGame.cs`, `PsnLibraryTitle.cs`, `SavePoint.Entities/Games/GamePsnTitle.cs` — new entities.
- `SavePoint.Entities/Users/ApplicationUser.cs` — PSN link fields.
- `SavePoint.DAL/Contexts/ApplicationDbContext.cs` — configuration; migration `*_PsnLibrary`.
- `SavePoint.DAL/Repositories(.Interfaces)/PsnLibraryRepository.cs` — rows, link fields.
- `SavePoint.DAL/Repositories(.Interfaces)/GameRepository.cs` — title-id and name lookups.
- `SavePoint.Common/Dtos/Psn/PsnDtos.cs` — client DTOs and API DTOs.
- `SavePoint.BusinessLogic/Services.Interfaces/IPsnClient.cs`, `IPsnLibraryService.cs`.
- `SavePoint.BusinessLogic/Services/Psn/PsnNames.cs`, `PsnLibraryMerger.cs`, `PsnLibraryCards.cs` — pure static logic.
- `SavePoint.BusinessLogic/Services/PsnLibraryService.cs` — link, import job, reads.
- `SavePoint.BusinessLogic/Services/IGDBImportService.cs` (+ interface), `BackgroundJobService.cs` — PSN title-id backfill.
- `SavePoint.Host/Services/Psn/PsnClient.cs` — Sony HTTP calls and auth.
- `SavePoint.Host/Controllers/PsnController.cs`; `Configuration/*` DI; `appsettings.json`, `.env.example`, `docker-compose.yml`.

Frontend (`SavePointFrontend/src/`):
- `lib/psnApi.ts`, `pages/PlayStationLibraryPage.tsx`, `components/PsnTrophiesSection.tsx`; `App.tsx`, `components/navbar.tsx`, `components/GameDetailsModal.tsx`.

---

### Task 1: Entities, database and repository

**Files:**
- Create: `SavePoint.Entities/Psn/PsnLibraryGame.cs`, `SavePoint.Entities/Psn/PsnLibraryTitle.cs`, `SavePoint.Entities/Games/GamePsnTitle.cs`, `SavePoint.DAL/Repositories.Interfaces/IPsnLibraryRepository.cs`, `SavePoint.DAL/Repositories/PsnLibraryRepository.cs`, migration `SavePoint.DAL/Migrations/*_PsnLibrary.cs`
- Modify: `SavePoint.Entities/Users/ApplicationUser.cs`, `SavePoint.Entities/Games/Game.cs`, `SavePoint.DAL/Contexts/ApplicationDbContext.cs`, `SavePoint.Host/Configuration/RepositoryConfiguration.cs`
- Test: `SavePoint.IntegrationTests/Database/PsnLibraryRepositoryTests.cs` (follow `SteamOnlyGameMergeTests.cs` for DB setup)

**Interfaces:**
- Produces:
  - `ApplicationUser`: `string? PsnAccountId`, `string? PsnOnlineId`, `string? PsnAvatarUrl`, `DateTime? PsnLastImportAt`, `bool PsnTrophiesVisible`, `bool PsnHistoryVisible`, `string? PsnTrophySummaryJson` (serialised `PsnTrophySummary`, Task 2).
  - `PsnLibraryGame : BaseEntity` with the spec's fields: `UserId`, `User`, `Guid? GameId`, `Game?`, `string? NpCommunicationId` (max 32), `string Name`, `string? IconUrl`, `string Platform` (max 8: `PS3|PS4|PS5|PSVITA`), `string? NpServiceName` (max 8), `int? TrophyProgress`, `int? EarnedPlatinum/EarnedGold/EarnedSilver/EarnedBronze`, `int? DefinedPlatinum/DefinedGold/DefinedSilver/DefinedBronze`, `DateTime? TrophiesUpdatedAt`, `ICollection<PsnLibraryTitle> Titles`. Playtime is **not** a column; it is summed from `Titles`.
  - `PsnLibraryTitle : BaseEntity`: `Guid PsnLibraryGameId`, `string UserId`, `string TitleId` (max 12), `int? PlaytimeMinutes`, `DateTime? LastPlayedAt`.
  - `GamePsnTitle`: key (`GameId`, `TitleId`), `TitleId` indexed (not unique: editions share ids across games rarely, first match wins). `Game.PsnTitles` collection.
  - `IPsnLibraryRepository`:
    - `Task<List<PsnLibraryGame>> GetForUserAsync(string userId)` — includes `Game` and `Titles`.
    - `Task ReplaceForUserAsync(string userId, IReadOnlyCollection<PsnLibraryGame> rows)` — upsert by NpCommunicationId, else by any TitleId; delete rows not present; one transaction.
    - `Task DeleteForUserAsync(string userId)`
    - `Task<List<PsnLibraryGame>> GetRowsForGameAsync(string userId, Guid gameId)`
    - `Task<(string? AccountId, DateTime? LastImportAt)> GetLinkAsync(string userId)`

- [ ] **Step 1: Write failing tests** in `PsnLibraryRepositoryTests`:
  - `Replace_InsertsUpdatesAndDeletes`: replace with rows A (np `NPWR1`), B (title `CUSA1` only); replace again with A' (np `NPWR1`, progress 50) and C → A updated in place (same Id, progress 50), B gone, C added; titles of B gone too.
  - `DeletingCatalogueGame_LeavesRowUnmatched`: row with `GameId = g`; delete game `g` → row still there, `GameId == null`.
  - `SamePsnAccount_CanBeLinkedByTwoUsers`: two users with the same `PsnAccountId` save without error.
- [ ] **Step 2:** `dotnet test SavePoint.IntegrationTests --filter PsnLibraryRepositoryTests` → fails to compile.
- [ ] **Step 3:** Add entities, `DbSet<PsnLibraryGame> PsnLibraryGames`, `DbSet<PsnLibraryTitle> PsnLibraryTitles`, `DbSet<GamePsnTitle> GamePsnTitles`, configuration per Global Constraints (filtered unique index on NpCommunicationId: `.HasFilter("\"NpCommunicationId\" IS NOT NULL")`, which works on PostgreSQL and SQLite), the repository, DI registration; then `dotnet ef migrations add PsnLibrary -p SavePoint.DAL -s SavePoint.Host`.
- [ ] **Step 4:** Tests pass; Release build with `-warnaserror` passes.
- [ ] **Step 5: Commit** `PlayStation library: tables and repository`.

### Task 2: PSN client

**Files:**
- Create: `SavePoint.Common/Dtos/Psn/PsnDtos.cs`, `SavePoint.BusinessLogic/Services.Interfaces/IPsnClient.cs`, `SavePoint.Host/Services/Psn/PsnClient.cs`
- Modify: `SavePoint.Host/Configuration/ExternalServicesConfiguration.cs`, `SavePoint.Host/appsettings.json` (`"Psn": { "Npsso": "" }`), `.env.example` (`PSN_NPSSO=`), `docker-compose.yml` (`Psn__Npsso: ${PSN_NPSSO:-}`)
- Test: `SavePoint.IntegrationTests/Psn/PsnClientTests.cs` (fake `HttpMessageHandler`, as `SteamClientTests`)

**Interfaces:**
- Produces (DTOs in `SavePoint.Common.Dtos.Psn`):
  - `PsnStatus { Ok, NotFound, Private, Unavailable, RateLimited }`; `record PsnResult<T>(PsnStatus Status, T? Value)`.
  - `record PsnProfile(string AccountId, string OnlineId, string? AvatarUrl)`
  - `record PsnTrophyCounts(int Platinum, int Gold, int Silver, int Bronze)`
  - `record PsnTrophySummary(int TrophyLevel, int Progress, int Tier, PsnTrophyCounts Earned)`
  - `record PsnTrophyTitle(string NpCommunicationId, string NpServiceName, string Name, string? IconUrl, string Platform, int Progress, PsnTrophyCounts Earned, PsnTrophyCounts Defined, DateTime? LastUpdatedAt)`
  - `record PsnPlayedTitle(string TitleId, string Name, string? ImageUrl, string Platform, int? PlaytimeMinutes, DateTime? LastPlayedAt)`
  - `record PsnTrophy(int Id, string Name, string? Description, string? IconUrl, string Grade, bool Hidden, bool Earned, DateTime? EarnedAt, double? EarnedRate)`
- Produces (`IPsnClient`, BusinessLogic):
  - `bool Available { get; }` (NPSSO configured)
  - `Task<PsnResult<PsnProfile>> FindProfileAsync(string onlineId, CancellationToken ct = default)`
  - `Task<PsnResult<PsnTrophySummary>> GetTrophySummaryAsync(string accountId, CancellationToken ct = default)`
  - `Task<PsnResult<IReadOnlyList<PsnTrophyTitle>>> GetTrophyTitlesAsync(string accountId, CancellationToken ct = default)` (all pages, hard cap 2,000 titles)
  - `Task<PsnResult<IReadOnlyList<PsnPlayedTitle>>> GetPlayedTitlesAsync(string accountId, CancellationToken ct = default)` (all pages, cap 2,000; categories `ps4_game,ps5_native_game`)
  - `Task<PsnResult<IReadOnlyDictionary<string, string>>> GetTrophyListIdsAsync(string accountId, IReadOnlyCollection<string> titleIds, CancellationToken ct = default)` — title id → NpCommunicationId, batches of ≤5
  - `Task<PsnResult<IReadOnlyList<PsnTrophy>>> GetTitleTrophiesAsync(string accountId, string npCommunicationId, string npServiceName, CancellationToken ct = default)` — definitions joined with the user's earned state
- `PsnOptions { string Npsso; bool ImportAvailable }` registered like `SteamOptions`; typed `HttpClient<PsnClient>` (15 s timeout); `IPsnClient` resolved from `PsnClient`.

Endpoint paths, the auth client id / basic-auth header, and JSON field names: take them from the `psn-api` npm package source (`src/authenticate/*`, `src/user/*`, `src/trophy/*`, `src/graphql`/`gamelist`), as the spec says. `playDuration` is ISO 8601 (`PT12H30M5S`) → `XmlConvert.ToTimeSpan` → whole minutes.

Auth: access token cached in memory (single `SemaphoreSlim`), refreshed with the refresh token before expiry, re-derived from NPSSO when refresh fails. Our token rejected (401 / 403 on auth) → `Unavailable` and `ILogger` warning `"PSN token expired or invalid; renew PSN_NPSSO"` — never the token.

- [ ] **Step 1: Write failing tests** (all with canned JSON shaped like psn-api's fixtures):
  - `NoNpsso_IsUnavailable_WithoutCallingSony`: `Available == false`; every method returns `Unavailable`; handler saw 0 requests.
  - `Auth_ExchangesNpssoOnce_AndReusesToken`: two calls → exactly one authorize + one token request.
  - `FindProfile_UnknownName_IsNotFound` (404) and `FindProfile_ReadsAccountIdAndAvatar`.
  - `TrophyTitles_ReadsPagesAndCounts`: two pages (`nextOffset`) → all titles; PS5 entry has `NpServiceName == "trophy2"`; `Earned.Platinum == 1`.
  - `TrophyTitles_Private_IsPrivate` (403 with PSN's "not allowed" error body).
  - `PlayedTitles_ParsesIsoDuration`: `"PT12H30M5S"` → 750 minutes; missing duration → null.
  - `TrophyListIds_BatchesOfFive`: 7 title ids → 2 requests.
  - `TooManyRequests_IsRateLimited` (429).
  - `ExpiredToken_IsUnavailable_AndLogDoesNotContainToken`: auth returns 401; captured log text doesn't contain the NPSSO value.
- [ ] **Step 2:** Run `dotnet test SavePoint.IntegrationTests --filter Psn` → fails.
- [ ] **Step 3:** Implement DTOs, `IPsnClient`, `PsnClient`, options, DI, config entries.
- [ ] **Step 4:** Tests pass; Release `-warnaserror` build passes.
- [ ] **Step 5: Commit** `PlayStation library: PSN client`.

### Task 3: Catalogue matching (title ids and names)

**Files:**
- Create: `SavePoint.BusinessLogic/Services/Psn/PsnNames.cs`
- Modify: `IIGDBImportService.cs`, `IGDBImportService.cs`, `BackgroundJobService.cs`, `IGameRepository.cs`, `GameRepository.cs`
- Test: `SavePoint.Tests/Services/PsnNamesTests.cs`, `SavePoint.IntegrationTests/Database/GamePsnTitleLookupTests.cs`

**Interfaces:**
- Produces:
  - `static class PsnNames { string Normalise(string name); string? TitleIdFromStoreId(string storeUid); }` — `TitleIdFromStoreId("UP9000-CUSA00552_00-THELASTOFUS00000")` → `"CUSA00552"`; regex `(CUSA|PPSA|NPUA|NPEA|NPUB|NPEB|PCSA|PCSE)\d{5}`.
  - `IGameRepository.Task<Dictionary<string, Guid>> GetIdsByPsnTitleIdsAsync(IEnumerable<string> titleIds)` (first match wins).
  - `IGameRepository.Task<Dictionary<string, Guid>> GetPlayStationIdsByNormalisedNameAsync(IEnumerable<string> normalisedNames)` — only games that have a platform whose name contains `"PlayStation"` or is `"PS Vita"`; key is `PsnNames.Normalise(game.Name)`; a name that maps to more than one game is left out (ambiguous → unmatched).
  - `IGameRepository.Task<int> AddPsnTitleIdsByExternalIdAsync(IReadOnlyDictionary<long, IReadOnlyCollection<string>> titleIdsByExternalId)`; `Task<List<long>> GetExternalIdsWithoutPsnTitlesAsync()`.
  - `IIGDBImportService.Task<int> BackfillPsnTitleIdsAsync()` and `Task<int> LinkPsnTitleIdsAsync(IReadOnlyCollection<string> titleIds)` — same shape as the Steam pair; IGDB `external_games` where `external_game_source` is any PlayStation Store source (look the ids up once via `external_game_sources` and keep them as constants with a comment), uid → `PsnNames.TitleIdFromStoreId`.
  - Background job `BackfillPsnTitleIds` auto-enqueued until it succeeds once (job type `"PsnTitleIdBackfill"`), mirroring step 6 of `BackgroundJobService`.

`Normalise`: lower-case; remove `™ ® ©`; replace `’` with `'`; drop a trailing ` (ps4)`, ` (ps5)`, ` ps4`, ` ps5`, ` - ps4 & ps5`, ` ps4 & ps5` (case-insensitive); collapse runs of non-alphanumeric characters to one space; trim.

- [ ] **Step 1: Write failing tests:**
  - `PsnNamesTests`: `Normalise("Marvel’s Spider-Man 2™")` == `Normalise("Marvel's Spider-Man 2")`; `Normalise("ASTRO's PLAYROOM (PS5)")` == `"astro s playroom"`; `Normalise("Hades")` != `Normalise("Hades II")`; `TitleIdFromStoreId` cases for CUSA, PPSA and a uid with no title id → null.
  - `GamePsnTitleLookupTests`: game with title `CUSA00552` found by that id; name lookup returns a PS4 game, skips a PC-only game of the same name, and skips a name shared by two PlayStation games.
- [ ] **Step 2:** Run both filters → fail.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Tests pass; Release build passes.
- [ ] **Step 5: Commit** `PlayStation library: match PSN titles to the catalogue`.

### Task 4: Merging PSN data into rows and cards (pure logic)

**Files:**
- Create: `SavePoint.BusinessLogic/Services/Psn/PsnLibraryMerger.cs`, `SavePoint.BusinessLogic/Services/Psn/PsnLibraryCards.cs`; API DTOs appended to `SavePoint.Common/Dtos/Psn/PsnDtos.cs`
- Test: `SavePoint.Tests/Services/PsnLibraryMergerTests.cs`, `PsnLibraryCardsTests.cs`

**Interfaces:**
- Consumes: Task 2 DTOs, Task 1 entities.
- Produces:
  - `static List<PsnLibraryGame> PsnLibraryMerger.Merge(string userId, IReadOnlyList<PsnTrophyTitle>? trophyTitles, IReadOnlyList<PsnPlayedTitle>? played, IReadOnlyDictionary<string, string> trophyListByTitleId)` — `null` list = that half is private. One row per distinct NpCommunicationId; each played title attaches as a `PsnLibraryTitle` to its trophy list's row, or becomes its own row (NpCommunicationId null) when it has none; duplicates by NpCommunicationId / TitleId collapse (first wins). `GameId` left null (matching is the service's job).
  - `PsnLibraryCardDto { Guid? GameId; GameCardDto? Game; string Name; string? IconUrl; IReadOnlyList<string> Platforms; int? TrophyProgress; bool Platinum; int? PlaytimeMinutes; DateTime? LastPlayedAt; }`
  - `static List<PsnLibraryCardDto> PsnLibraryCards.Group(IReadOnlyList<PsnLibraryGame> rows, Func<Game, GameCardDto> toCard)` — rows with the same non-null GameId → one card: max `TrophyProgress`, `Platinum` if any row has `EarnedPlatinum > 0`, summed playtime (null if all null), latest of last played and `TrophiesUpdatedAt` as `LastPlayedAt` fallback only when no title has a last-played date; platforms distinct, PS5 first. Unmatched rows → one card each. Ordered by `LastPlayedAt` desc, nulls last.
  - `PsnStatusDto { bool Linked; string? OnlineId; string? AvatarUrl; PsnTrophySummary? Trophies; bool TrophiesVisible; bool HistoryVisible; DateTime? LastImportAt; bool ImportAvailable; int Games; int InCatalogue; }`
  - `PsnGameTrophiesDto { bool InLibrary; IReadOnlyList<PsnTrophyListDto> Lists; }`, `PsnTrophyListDto { string Platform; int? Progress; bool Unavailable; IReadOnlyList<PsnTrophy> Trophies; }`

- [ ] **Step 1: Write failing tests:**
  - `Merge_CrossGenListWithTwoTitles_IsOneRowWithBothTitles` (`NPWR1` ↔ `CUSA1`, `PPSA1`; playtime 60 + 30 kept per title).
  - `Merge_Ps3ListWithoutTitle_AndPlayedTitleWithoutList_AreBothRows`.
  - `Merge_DuplicatesAcrossPages_Collapse`.
  - `Merge_TrophiesPrivate_RowsFromPlayedOnly` (trophyTitles null) and `Merge_HistoryPrivate_RowsFromTrophiesOnly`.
  - `Group_Ps4AndPs5ListsOfSameGame_OneCard` (progress 40 / 100 → 100, platinum true, playtime 90, platforms `["PS5","PS4"]`).
  - `Group_UnmatchedRows_StayApart_AndSortByLastPlayed`.
- [ ] **Step 2:** `dotnet test SavePoint.Tests --filter PsnLibrary` → fails.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Tests pass.
- [ ] **Step 5: Commit** `PlayStation library: merge PSN titles into library rows`.

### Task 5: Library service (link, import job, reads)

**Files:**
- Create: `SavePoint.BusinessLogic/Services.Interfaces/IPsnLibraryService.cs`, `SavePoint.BusinessLogic/Services/PsnLibraryService.cs`
- Modify: `SavePoint.Host/Configuration/BusinessServicesConfiguration.cs`
- Test: `SavePoint.Tests/Services/PsnLibraryServiceTests.cs` (Moq, like `SteamLibraryServiceTests`)

**Interfaces:**
- Consumes: `IPsnClient`, `IPsnLibraryRepository`, `IGameRepository` (Task 3 lookups), `IIGDBImportService.LinkPsnTitleIdsAsync`, `IBackgroundJobClient`, `IMemoryCache`, `UserManager<ApplicationUser>` or the repository for user fields (match how `SteamLibraryService` reaches user data).
- Produces (`IPsnLibraryService`):
  - `Task<PsnStatusDto> GetStatusAsync(string userId)`
  - `Task<PsnLinkOutcome> LinkAsync(string userId, string onlineId)` — `enum PsnLinkOutcome { Linked, NotFound, Private, Unavailable }`. Trims input; rejects empty or > 16 chars as `NotFound` without calling PSN. Probes trophy titles and played titles; `Private` only when both are private; stores account id, PSN's spelling of the online id, avatar, both visibility flags, trophy summary JSON; enqueues `ImportAsync`.
  - `Task UnlinkAsync(string userId)` — clears user PSN fields and rows.
  - `Task<bool> RequestImportAsync(string userId)` — false when `PsnLastImportAt` is under 10 minutes ago; else enqueues.
  - `[Queue("import")] [AutomaticRetry(Attempts = 2)] [DisplayName("Import PlayStation library for a user")] Task ImportAsync(string userId)` — re-reads the link; not linked → return. Fetch summary, trophy titles, played titles, trophy-list ids for played title ids; any `Unavailable`/`RateLimited` → throw (Hangfire retries) without touching rows; `Private` → treat that half as null and update the visibility flag. Merge (Task 4); call `LinkPsnTitleIdsAsync` for title ids not known; match by title id, then by normalised name; before writing, re-check the stored account id equals the one fetched (unlinked/relinked meanwhile → return); `ReplaceForUserAsync`; set `PsnLastImportAt`.
  - `Task<List<PsnLibraryCardDto>> GetLibraryAsync(string userId)` — `PsnLibraryCards.Group`.
  - `Task<PsnGameTrophiesDto> GetGameTrophiesAsync(string userId, Guid gameId, CancellationToken ct = default)` — rows for the game with a NpCommunicationId; each list via `GetTitleTrophiesAsync`, cached 10 min under `psn:{userId}:{npCommunicationId}`; a failed list → `Unavailable = true`, others still shown; lists PS5 first; trophies ordered earned first (newest first), then unearned by `EarnedRate` desc; hidden unearned → name `"Hidden trophy"`, description null. Not linked or no rows → `InLibrary = false`.

- [ ] **Step 1: Write failing tests:**
  - `Link_TrimsName_AndStoresPsnSpelling` ("  some_user " → client called with "some_user"; stored online id "Some_User").
  - `Link_BothPrivate_IsPrivate_AndStoresNothing`; `Link_OnlyHistoryPrivate_Links_WithHistoryHidden`.
  - `Link_TooLongName_IsNotFound_WithoutCallingPsn`.
  - `RequestImport_WithinTenMinutes_IsRefused`.
  - `Import_MatchesByTitleIdThenName` (one row matched via title id, one via name, one unmatched).
  - `Import_TokenExpiresMidway_Throws_AndKeepsRows` (`GetPlayedTitlesAsync` → Unavailable; `ReplaceForUserAsync` never called).
  - `Import_UnlinkedMeanwhile_WritesNothing`.
  - `GameTrophies_TwoLists_Ps5First_OneFailing_IsMarkedUnavailable`.
  - `GameTrophies_HiddenUnearned_IsMasked_AndOrdering`.
  - `GameTrophies_SecondCall_UsesCache` (client called once).
- [ ] **Step 2:** `dotnet test SavePoint.Tests --filter PsnLibraryServiceTests` → fails.
- [ ] **Step 3:** Implement and register (`AddScoped<IPsnLibraryService, PsnLibraryService>`; `AddMemoryCache` if not already registered).
- [ ] **Step 4:** Tests pass; Release build passes.
- [ ] **Step 5: Commit** `PlayStation library: link and import job`.

### Task 6: API

**Files:**
- Create: `SavePoint.Host/Controllers/PsnController.cs`
- Test: `SavePoint.IntegrationTests/Psn/PsnControllerTests.cs` (replace `IPsnClient` with a fake through the fixture's test services, as other integration tests swap services)

**Interfaces:**
- Consumes: `IPsnLibraryService`.
- Produces (`[Route("api/psn")] [Authorize]`):
  - `GET api/psn` → `PsnStatusDto`
  - `POST api/psn/link` body `{ "onlineId": string }` → 200 status | 404 `{ message: "No PlayStation account with that name." }` | 409 `{ message: "Trophies and game history are both private. Set them to Anyone in PlayStation privacy settings." }` | 503 `{ message: "PlayStation isn't available right now." }`; rate-limited with the same policy the Steam import uses.
  - `DELETE api/psn/link` → 204
  - `POST api/psn/import` → 202 | 429 `{ message: "You can refresh once every 10 minutes." }`
  - `GET api/psn/library` → `PsnLibraryCardDto[]`
  - `GET api/psn/games/{gameId:guid}` → `PsnGameTrophiesDto`

- [ ] **Step 1: Write failing tests:** anonymous `GET api/psn` → 401; link unknown name → 404; link then `GET api/psn` → `linked: true`, response body never contains the configured fake NPSSO string; `DELETE` → status unlinked.
- [ ] **Step 2:** Run → fails.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** All backend tests pass; `dotnet build SavePointBackend.sln -c Release -warnaserror` passes.
- [ ] **Step 5: Commit** `PlayStation library: API`.

### Task 7: Tabs open to signed-out visitors

**Files:**
- Create: `SavePointFrontend/src/lib/authEvents.ts`, `src/components/BlurredCoversBackdrop.tsx`, `src/components/SignInToConnect.tsx`
- Modify: `src/components/navbar.tsx`, `src/pages/SteamLibraryPage.tsx`
- Test: `src/test/components/SignInToConnect.test.tsx`

**Interfaces:**
- Produces:
  - `authEvents.ts`: `export const OPEN_LOGIN_EVENT = 'savepoint:open-login'`; `export function requestLogin(): void` (dispatches it on `window`). The navbar listens and opens its existing `LoginModal`.
  - `BlurredCoversBackdrop` — the Steam page's blurred popular-covers backdrop moved into a component (`children` rendered in the centred panel); uses the public `/api/game/popular/1`, so it works signed out.
  - `SignInToConnect({ platform: string })` — panel text "Sign in to connect your {platform} library" and an ink button "Sign in" calling `requestLogin()`.
- Navbar: `/steam` "Steam library" and `/playstation` "PlayStation" (Task 8) are shown for everyone, not only when signed in.
- Steam page, `!user` branch: backdrop + `SignInToConnect platform="Steam"` instead of the plain "Sign in to see your Steam library" text; no `api/steam` request while signed out. After signing in the page shows the normal connect/linked state without a reload (it already reacts to `user`).

- [ ] **Step 1: Write failing tests:** `SignInToConnect` renders "Sign in to connect your Steam library"; clicking "Sign in" dispatches `savepoint:open-login` (spy on `window.dispatchEvent`).
- [ ] **Step 2:** `npx vitest run src/test/components/SignInToConnect.test.tsx` → fails.
- [ ] **Step 3:** Implement; navbar adds/removes the event listener in an effect.
- [ ] **Step 4:** Lint, build, all Vitest pass. Browser check signed out: `/steam` shows the teaser, "Sign in" opens the sign-in window, network tab shows no `/api/steam` call.
- [ ] **Step 5: Commit** `Steam library tab visible when signed out`.

### Task 8: PlayStation tab and trophies section

**Files:**
- Create: `SavePointFrontend/src/lib/psnApi.ts`, `src/lib/psnApi.test.ts`, `src/pages/PlayStationLibraryPage.tsx`, `src/components/PsnTrophiesSection.tsx`
- Modify: `src/App.tsx` (route `/playstation`), `src/components/navbar.tsx` (`{ to: '/playstation', label: 'PlayStation' }` after "Steam library", shown to everyone per Task 7), `src/components/GameDetailsModal.tsx` (render `<PsnTrophiesSection key={`psn-${game.id}`} gameId={game.id} />` after the Steam section under the same `nameKnown && user` condition)

**Interfaces:**
- Consumes: Task 6 endpoints; Task 7 `BlurredCoversBackdrop` and `SignInToConnect`; existing `GameCard`, `formatHours` from `steamApi.ts` (move to `src/lib/format.ts` if both need it).
- Produces in `psnApi.ts`: types `PsnStatus`, `PsnLibraryCard`, `PsnTrophy`, `PsnTrophyList`, `PsnGameTrophies`; `type PsnSort = 'recent' | 'playtime' | 'trophies' | 'name'`; `sortPsnCards(cards, sort): PsnLibraryCard[]`; `availableSorts(status): PsnSort[]` (drops `trophies` when trophies hidden, `playtime` when history hidden); `cardDetail(card): string` (e.g. `"41 h played · 72% trophies · Platinum"`, parts omitted when null).

Page states:
- Signed out: backdrop + `SignInToConnect platform="PlayStation"`; no `api/psn` request.
- Not linked: backdrop + panel — heading "Connect PlayStation", input "PSN online ID", button "Find my profile", one line "Your trophies or game history need to be visible to Anyone in PlayStation privacy settings." Errors from 404/409/503 shown under the input.
- Import not available on this server: same panel, input disabled, "PlayStation import isn't set up on this server yet."
- Linked: header (avatar, online ID, "Trophy level 312", "12 platinum · 80 gold · 240 silver · 1,100 bronze" as text, "62 games · 48 in the catalogue"), "Refresh" and "Unlink" buttons; notice line when one half is hidden naming the setting; "Recently played" row (up to 6, only when history visible); "All games" grid with sort select kept in `?sort=`; matched cards open the details window, unmatched cards show PSN's square icon on a neutral card, not clickable. Rechecks the library 20 s, 60 s and 150 s after link or refresh (as the Steam page does).
- `PsnTrophiesSection`: heading "Your PlayStation trophies"; nothing rendered when `inLibrary` is false; one block per list labelled by platform with progress bar; 8 trophies then "Show all"; each row: icon, name, description, grade word, earned date or "Locked", "x% of players".

- [ ] **Step 1: Write failing Vitest tests** in `psnApi.test.ts`: `sortPsnCards` by trophies puts nulls last; by name is case-insensitive; `availableSorts` hides `playtime` when `historyVisible` is false; `cardDetail` omits missing parts and adds "Platinum".
- [ ] **Step 2:** `npx vitest run src/lib/psnApi.test.ts` → fails.
- [ ] **Step 3:** Implement helpers, page, section, wiring.
- [ ] **Step 4:** `npm run lint`, `npx vite build`, `npx vitest run` all pass.
- [ ] **Step 5: Commit** `PlayStation library: tab and trophies section`.

### Task 9: End-to-end check and docs

**Files:**
- Modify: `docs/homeserver.md` (how to get an NPSSO, where it goes, renewing every ~2 months, CSP `img-src` hosts `https://*.playstation.net https://*.playstation.com`)

- [ ] **Step 1:** Extend the scratchpad mock API (outside the repo) with `/api/psn*` responses covering: not linked, linked with both halves, history hidden, a PS4+PS5 merged card, unmatched cards, trophies with a hidden and a failed list.
- [ ] **Step 2:** `preview_start` "frontend-dotnet"; check `/playstation` and `/steam` signed out and in each state, the sort select (including hidden options), a details window with both trophy sections; no console errors.
- [ ] **Step 3:** Full backend tests, Release `-warnaserror` build, frontend lint/build/tests.
- [ ] **Step 4: Commit** `Docs: PlayStation library setup`.
