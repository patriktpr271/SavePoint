# Wider Catalogue and IGDB Search Fallback Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Widen the IGDB catalogue filter to "at least 1 rating or 1 hype". When a search finds fewer than 5 local games, show IGDB games that aren't in SavePoint yet, and import the one a visitor (signed in or not) picks.

**Architecture:** A thin `IIgdbSearchClient` wraps the IGDB `search` call, so the logic around it can be unit-tested (`IGDBClient` can't be mocked). `IgdbFallbackService` owns caching, the "already in SavePoint" filter, the global concurrency gate and the daily import cap, and reports an outcome status. It imports through a new `IIGDBImportService.ImportOnDemandGameAsync`, which saves through a race-safe `IGameRepository.AddOrGetAsync`. `GameController` exposes two anonymous endpoints with per-client rate-limit policies. The frontend gets an API module, a hook and an `IgdbResults` section, used by `GameGrid` and the list's "add a game" box.

**Tech Stack:** ASP.NET Core net10.0, EF Core (PostgreSQL prod, SQLite tests), IGDB .NET client (RestEase), xUnit + Moq + FluentAssertions, React/TS + Tailwind/daisyUI, Vitest + Testing Library.

**Spec:** `docs/superpowers/specs/2026-12-12-igdb-search-fallback-design.md`

## Global Constraints

- Catalogue filter: `game_type = (0,4,8,9,10) & version_parent = null & cover != null & (total_rating_count >= 1 | hypes >= 1)`.
- On-demand filter: `game_type = (0,4,8,9,10) & version_parent = null` (no cover or rating requirement).
- Fallback runs when the trimmed term is 3–100 characters and the local total is **fewer than 5**. On the games page it also requires that search is the only active filter and that page 1 is showing.
- IGDB search asks for `limit 20` and returns at most **10** games not in SavePoint, in IGDB's order.
- Search cache: **1 hour** per lower-cased trimmed term, in a dedicated cache with at most **1,000** entries. The "already in SavePoint" filter runs on every request.
- Limits: per client **20** searches/min and **10** imports/min. Globally **2** IGDB calls at a time (wait at most **5 s** for a slot) and **500** new imports per UTC day. Settings `RateLimit:IgdbSearchesPerMinute`, `RateLimit:IgdbImportsPerMinute`, `RateLimit:IgdbConcurrency`, `RateLimit:IgdbImportsPerDay`.
- IGDB failure or 429 on these endpoints: **no retries**. Search gives 503, import gives 503.
- UI copy: heading "Not in SavePoint yet". Line "From IGDB. Picking one adds it to SavePoint." Busy line "Searching IGDB…". Row error "Couldn't add this game. Try again."
- Visual direction (2026-12-02): graphite theme, ink primary buttons, no pills, gradients, blur, emoji, all-caps eyebrows or dashed placeholder boxes.
- Import logs carry the IGDB id and name, never an IP address.
- `dotnet build SavePointBackend/SavePointBackend.sln -c Release -warnaserror` clean, and both backend test projects plus `npm test -- --run` (in `SavePointFrontend`) green before each commit.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Never commit `.env` or `.claude/`.

## Review Focus

1. **A term with quotes or a backslash** (`Tom Clancy's "The Division"`) must not break the IGDB query. Clean it like `ImportPsnGamesByNamesAsync` does. Tested in Task 3.
2. **Two visitors importing the same game at the same moment** must both get the same SavePoint id, with no 500. Tested in Task 2.
3. **Importing a game someone already imported** (stale results list) returns the existing id and doesn't count toward the daily cap. Tested in Task 3.
4. **Typing fast in the list box** must not show IGDB results for an older term after newer ones. The hook aborts the previous request. Tested in Task 6.
5. **The games page with a genre filter and a search** that finds 0 shows no IGDB section. Tested in Task 6.

---

### Task 1: Widen the catalogue filter and add the on-demand condition

**Files:**
- Modify: `SavePointBackend/SavePoint.BusinessLogic/Services/IgdbGameFilter.cs`
- Modify: `docs/homeserver.md` (first-run step 2 describing `biannual-full-sync`)
- Test: `SavePointBackend/SavePoint.Tests/Services/IGDBImportServiceTests.cs`

**Interfaces — Produces:** `IgdbGameFilter.MinRatingCount = 1`, `IgdbGameFilter.MinHypes = 1`, `public static string IgdbGameFilter.OnDemandCondition`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void IgdbGameFilter_LetsInGamesWithOneRatingOrOneHype()
{
    IgdbGameFilter.MinRatingCount.Should().Be(1);
    IgdbGameFilter.MinHypes.Should().Be(1);
    IgdbGameFilter.Condition.Should().Contain("(total_rating_count >= 1 | hypes >= 1)");
}

[Fact]
public void IgdbGameFilter_OnDemandCondition_KeepsGameTypesAndEditionRuleOnly()
{
    IgdbGameFilter.OnDemandCondition.Should().Be("game_type = (0,4,8,9,10) & version_parent = null");
}
```

- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.Tests --filter IgdbGameFilter`. Expected: the 2 new tests FAIL.
- [ ] **Step 3:** Set both constants to 1, and update their XML docs to say why ("at least one person rated or follows it"). Add `OnDemandCondition` built from `IncludedGameTypes`, and make `Condition` start with it. In `docs/homeserver.md`, change the filter description to "at least 1 IGDB rating, or 1 hype if unreleased". Add: "After upgrading from the 10-rating filter, trigger `biannual-full-sync` once. It adds only the missing games (about 31,000, roughly 10 minutes)."
- [ ] **Step 4:** Run `dotnet test SavePointBackend/SavePoint.Tests --filter IgdbGameFilter`. Expected: all PASS.
- [ ] **Step 5:** Commit: `Catalogue: import games with at least one rating or hype`.

### Task 2: Race-safe single-game insert

**Files:**
- Modify: `SavePointBackend/SavePoint.DAL/Repositories.Interfaces/IGameRepository.cs`, `SavePointBackend/SavePoint.DAL/Repositories/GameRepository.cs`
- Test: `SavePointBackend/SavePoint.IntegrationTests/Database/GameRepositoryTests.cs`

**Interfaces — Produces:** `Task<Guid> IGameRepository.AddOrGetAsync(Game game)`. Saves `game` (whose `ExternalId` must be set) and returns its `Id`. If the save fails because a game with the same `ExternalId` already exists, it clears tracking and returns that game's `Id`. Other failures are rethrown.

- [ ] **Step 1: Write the failing tests** (follow the file's existing SQLite context setup)
  - `AddOrGetAsync_NewGame_SavesAndReturnsItsId`: returns `game.Id`, and the game can be read back by `ExternalId`.
  - `AddOrGetAsync_SameExternalIdSavedMeanwhile_ReturnsTheExistingId`: save game A with `ExternalId = 42` through a second repository/context instance, then call `AddOrGetAsync` with game B (`ExternalId = 42`, a different `Id`) on the first. Assert the result is A's `Id` and that exactly one game with `ExternalId = 42` exists.
  - `AddOrGetAsync_OtherFailure_Throws`: a game with `Name = null!` throws `DbUpdateException`.
- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.IntegrationTests --filter AddOrGetAsync`. Expected: FAIL (method missing).
- [ ] **Step 3:** Implement. Catch `DbUpdateException`, call `ClearTracking()`, then look up by `ExternalId` with `AsNoTracking`. If found, return its id; otherwise rethrow. This works for PostgreSQL 23505 and SQLite constraint errors alike.
- [ ] **Step 4:** Run the same command. Expected: PASS.
- [ ] **Step 5:** Commit: `Games: add-or-get by IGDB id for concurrent imports`.

### Task 3: IGDB search client, fallback service, on-demand import

**Files:**
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services.Interfaces/IIgdbSearchClient.cs` (with record `IgdbSearchHit`)
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services/Igdb/IgdbSearchClient.cs`
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services.Interfaces/IIgdbFallbackService.cs` (with the outcome types below)
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services/Igdb/IgdbFallbackService.cs`
- Create: `SavePointBackend/SavePoint.BusinessLogic/Services/Igdb/IgdbOnDemandGate.cs`
- Modify: `SavePointBackend/SavePoint.BusinessLogic/Services.Interfaces/IIGDBImportService.cs`, `SavePointBackend/SavePoint.BusinessLogic/Services/IGDBImportService.cs`
- Modify: `SavePointBackend/SavePoint.Common/Helpers/IgdbImageUrl.cs` (size overload)
- Modify: `SavePointBackend/SavePoint.Host/Configuration/BusinessServicesConfiguration.cs`
- Test: `SavePointBackend/SavePoint.Tests/Services/IgdbFallbackServiceTests.cs`, `IgdbOnDemandGateTests.cs`, `SavePointBackend/SavePoint.Tests/Helpers/IgdbImageUrlTests.cs`

**Interfaces — Consumes:** `IgdbGameFilter.OnDemandCondition` (Task 1), `IGameRepository.AddOrGetAsync` (Task 2), the existing `IGameRepository.GetExistingExternalIdsAsync` and `GetIdsByExternalIdsAsync`.

**Interfaces — Produces:**

```csharp
public sealed record IgdbSearchHit(long IgdbId, string Name, string? CoverUrl, int? ReleaseYear);
public interface IIgdbSearchClient
{
    /// <summary>IGDB "search" over OnDemandCondition. CoverUrl already small-size, https.</summary>
    Task<IReadOnlyList<IgdbSearchHit>> SearchAsync(string term, int limit, CancellationToken ct);
}

public enum IgdbFallbackStatus { Ok, NotFound, Busy, QuotaExceeded, Unavailable }
public sealed record IgdbSearchOutcome(IgdbFallbackStatus Status, IReadOnlyList<IgdbSearchHit> Games);
public sealed record IgdbImportOutcome(IgdbFallbackStatus Status, Guid? GameId);
public interface IIgdbFallbackService
{
    Task<IgdbSearchOutcome> SearchAsync(string term, CancellationToken ct);
    Task<IgdbImportOutcome> ImportAsync(long igdbId, CancellationToken ct);
}

// IIGDBImportService
/// Imports one game if it passes OnDemandCondition. Returns its SavePoint id (existing or new), or null if IGDB has no such allowed game.
Task<Guid?> ImportOnDemandGameAsync(long igdbId);

// IgdbImageUrl
public const string SmallCoverSize = "t_cover_small_2x";
public static string? ToCoverUrl(string? url, string size);   // existing ToCoverUrl(url) calls this with CoverSize

// IgdbOnDemandGate (singleton; ctor: IConfiguration, TimeProvider)
public Task<IDisposable?> TryEnterAsync(CancellationToken ct);   // null after 5 s without a slot
public bool TryTakeDailyImport();                                 // false once 500 taken this UTC day
```

- [ ] **Step 1: Write the failing tests**
  - `IgdbImageUrlTests.ToCoverUrl_WithSize_SwapsTheSizeToken`: `ToCoverUrl("//images.igdb.com/igdb/image/upload/t_thumb/co1.jpg", IgdbImageUrl.SmallCoverSize)` == `"https://images.igdb.com/igdb/image/upload/t_cover_small_2x/co1.jpg"`.
  - `IgdbOnDemandGateTests`:
    - `TryEnterAsync_ThirdCallerWaitsUntilASlotFrees`: with concurrency 2, hold 2 slots; the 3rd task doesn't complete until one is disposed.
    - `TryTakeDailyImport_StopsAt500AndResetsNextUtcDay`: use `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing` (add it to the test project). 500 calls return true, the 501st false; advance to the next UTC day and it returns true again.
  - `IgdbFallbackServiceTests`, using mocks of `IIgdbSearchClient`, `IGameRepository`, `IIGDBImportService` and a real gate:
    - `Search_DropsGamesAlreadyInSavePoint_AndReturnsAtMost10`: client returns 14 hits (ids 1–14), the repository says 2 and 5 exist. Result is `Ok` with ids `1,3,4,6,7,8,9,10,11,12` in that order. The client was called with `limit 20`.
    - `Search_SameTermDifferentCase_CallsIgdbOnce`: search "Zelda", then " zelda ". The client is called once, and the existing-ids filter runs twice.
    - `Search_PassesQuotesAndBackslashesAsSpaces`: term `a"b\c` reaches the client as `a b c`.
    - `Search_IgdbThrows_ReturnsUnavailable_AndCachesNothing`: the client throws `HttpRequestException`, giving `Unavailable`. A second call calls the client again.
    - `Import_GameAlreadyInSavePoint_ReturnsItsId_WithoutTakingQuota`: `GetIdsByExternalIdsAsync` returns the id, giving `Ok` with that id. `ImportOnDemandGameAsync` is never called, and after 500 more imports the cap still allows one (the existing hit didn't count).
    - `Import_NotOnIgdb_ReturnsNotFound`: `ImportOnDemandGameAsync` returns null, giving `NotFound`.
    - `Import_DailyCapReached_ReturnsQuotaExceeded`: config `RateLimit:IgdbImportsPerDay = 1`. The first import is `Ok`, the second (a different id) is `QuotaExceeded`.
    - `Import_IgdbThrows_ReturnsUnavailable`.
- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.Tests --filter "IgdbFallback|IgdbOnDemandGate|IgdbImageUrl"`. Expected: compile FAIL (types missing).
- [ ] **Step 3: Implement**
  - `IgdbSearchClient`: one `IGDBClient.QueryAsync<IGDB.Models.Game>` call, `search "<term>"; fields id,name,cover.url,first_release_date; where <OnDemandCondition>; limit <limit>;`. Skip hits without an id or name. No `WithRetry`.
  - `IgdbFallbackService`: the term cleaning (`"` and `\` become spaces, collapse runs of whitespace, trim) and the cache key (cleaned, lower-invariant) live here. Use a private `MemoryCache` with `SizeLimit = 1000`, `Size = 1` per entry and a 1-hour absolute expiry. Take a gate slot only on a cache miss, and return `Busy` if there isn't one. Import order: existing check, then `TryTakeDailyImport`, then gate slot, then `ImportOnDemandGameAsync`. Catch `ApiException`, `HttpRequestException` and `TaskCanceledException` (not `ct` cancellation) and return `Unavailable`. Log imports at Information with IGDB id and name.
  - `IGDBImportService.ImportOnDemandGameAsync`: return the existing id if found. Otherwise query `fields <GAME_FIELDS>; where id = <id> & <OnDemandCondition>; limit 1;` with no `WithRetry` (return null on empty). Build reference data from only that game's genre, platform and company ids via `GetByExternalIds`; don't call `LoadReferenceDataAsync`. Then `CreateGameEntity`, `AddOrGetAsync`, `ImportPopularityForGamesBatch` for that one id, and return the id.
  - DI: `IIgdbSearchClient` scoped, `IIgdbFallbackService` scoped, `IgdbOnDemandGate` singleton, and `TimeProvider.System` via `TryAddSingleton`.
- [ ] **Step 4:** Run the same command, then the whole `SavePoint.Tests` project. Expected: PASS.
- [ ] **Step 5:** Commit: `IGDB fallback: search, gate and on-demand import`.

### Task 4: Endpoints and rate limits

**Files:**
- Modify: `SavePointBackend/SavePoint.Host/Controllers/GameController.cs`
- Modify: `SavePointBackend/SavePoint.Host/Configuration/HostingConfiguration.cs`, `SavePointBackend/SavePoint.Host/appsettings.json` (`RateLimit` section, the four keys with their defaults)
- Test: `SavePointBackend/SavePoint.IntegrationTests/Api/IgdbFallbackEndpointTests.cs`

**Interfaces — Consumes:** `IIgdbFallbackService` and its outcome types (Task 3).

**Interfaces — Produces (HTTP, anonymous):**
- `GET /api/game/igdb-search?q=<term>`:
  - `200 [{ igdbId, name, coverUrl, releaseYear }]`
  - `400` if the trimmed `q` is shorter than 3 or longer than 100 characters
  - `429` for `Busy`
  - `503` for `Unavailable`
  - `[OutputCache(NoStore = true)]`, policy `HostingConfiguration.IgdbSearchRateLimitPolicy = "igdb-search"`
- `POST /api/game/igdb/{igdbId:long}/import`:
  - `200 { id }`
  - `404` for `NotFound`
  - `429` for `Busy` or `QuotaExceeded`
  - `503` for `Unavailable`
  - policy `HostingConfiguration.IgdbImportRateLimitPolicy = "igdb-import"`
- Error bodies use the controller's existing `{ Message = ... }` shape.

- [ ] **Step 1: Write the failing tests.** Use `WebApplicationFixture` with `ConfigureTestServices`, replacing `IIgdbFallbackService` with a Moq mock, as `PsnControllerTests` does.
  - `Search_Anonymous_ReturnsGames`: mock `Ok` with one hit. Response 200, and the JSON has `igdbId`, `name`, `coverUrl`, `releaseYear`.
  - `Search_TermTooShortOrTooLong_Returns400`: `"ab"`, `"  ab  "`, 101 characters.
  - `Search_Unavailable_Returns503`, `Search_Busy_Returns429`.
  - `Import_Anonymous_ReturnsGameId`: mock `Ok` with a Guid. Response 200 `{ id }`.
  - `Import_NotFound_Returns404`, `Import_QuotaExceeded_Returns429`.
  - `Search_21stRequestInAMinuteFromOneClient_Returns429`: config `RateLimit:IgdbSearchesPerMinute = 20`.
- [ ] **Step 2:** Run `dotnet test SavePointBackend/SavePoint.IntegrationTests --filter IgdbFallbackEndpoint`. Expected: FAIL (404 routes).
- [ ] **Step 3:** Implement the two actions and the two fixed-window per-`ClientKey` policies, next to `SearchRateLimitPolicy`. Pass `HttpContext.RequestAborted` to the service.
- [ ] **Step 4:** Run the same command, then the whole integration project. Expected: PASS. Existing `GameControllerTests` still pass (`GET {id}` is unaffected).
- [ ] **Step 5:** Commit: `IGDB fallback: anonymous search and import endpoints`.

### Task 5: Frontend API module and hook

**Files:**
- Create: `SavePointFrontend/src/lib/igdbFallback.ts`
- Create: `SavePointFrontend/src/hooks/useIgdbFallback.ts`
- Test: `SavePointFrontend/src/lib/igdbFallback.test.ts`, `SavePointFrontend/src/hooks/useIgdbFallback.test.ts`

**Interfaces — Produces:**

```ts
export interface IgdbSearchHit { igdbId: number; name: string; coverUrl: string | null; releaseYear: number | null; }
export const IGDB_FALLBACK_BELOW = 5;
export const shouldSearchIgdb: (term: string, localTotal: number) => boolean; // 3–100 trimmed chars && localTotal < 5
export const searchIgdb: (term: string, signal?: AbortSignal) => Promise<IgdbSearchHit[]>; // throws on non-2xx
export const importIgdbGame: (igdbId: number) => Promise<string>; // POST, returns SavePoint id; throws on non-2xx
export const toGameCard: (hit: IgdbSearchHit, id: string) => GameCardDto; // rating 0, releaseDate `${year}-01-01` or ''

// hooks/useIgdbFallback.ts
export function useIgdbFallback(term: string, localTotal: number | null, enabled: boolean):
  { games: IgdbSearchHit[]; loading: boolean };  // localTotal null = local search still loading → idle
```

- [ ] **Step 1: Write the failing tests** (`adminApi.test.ts` style, stubbing `fetch`)
  - `shouldSearchIgdb`: `('ab', 0)` false, `('  abc ', 4)` true, `('abc', 5)` false, 101 chars false.
  - `searchIgdb` calls `/api/game/igdb-search?q=Half-Life%202` and returns the parsed array. It throws on 503.
  - `importIgdbGame(7)` POSTs to `/api/game/igdb/7/import` with `credentials: 'include'` and returns `id`. It throws on 429.
  - Hook (`renderHook`): disabled or `localTotal` null means no fetch. Enabled `('zelda', 0)` fetches once and returns games. Changing the term to `'zeldb'` aborts the first request's signal, so a late first response doesn't replace the second. A fetch failure gives `games: []` and `loading: false`.
- [ ] **Step 2:** Run `npm test -- --run src/lib/igdbFallback src/hooks/useIgdbFallback` in `SavePointFrontend`. Expected: FAIL.
- [ ] **Step 3:** Implement. The hook uses an `AbortController` per effect run, aborts it in the cleanup, and ignores `AbortError`.
- [ ] **Step 4:** Run the same command. Expected: PASS.
- [ ] **Step 5:** Commit: `IGDB fallback: frontend API and hook`.

### Task 6: `IgdbResults` section on the games page and in the list box

**Files:**
- Create: `SavePointFrontend/src/components/IgdbResults.tsx`
- Modify: `SavePointFrontend/src/components/videogames/GameGrid.tsx`, `SavePointFrontend/src/pages/ListDetailPage.tsx`
- Test: `SavePointFrontend/src/components/IgdbResults.test.tsx`, `SavePointFrontend/src/components/videogames/GameGrid.test.tsx`

**Interfaces — Consumes:** everything Task 5 produces, `useGameDialog().openGame` and `ListDetailPage`'s `addGameToList(gameId)`.

**Interfaces — Produces:** `IgdbResults: React.FC<{ games: IgdbSearchHit[]; loading: boolean; onPicked: (game: GameCardDto) => void }>`.

- [ ] **Step 1: Write the failing tests**
  - `IgdbResults`:
    - `loading` with no games shows "Searching IGDB…".
    - Games render the heading "Not in SavePoint yet", the line "From IGDB. Picking one adds it to SavePoint.", and one button per game with its name and year.
    - Clicking a row calls `importIgdbGame` (mocked) and then `onPicked` with `toGameCard(hit, id)`. Other rows are disabled meanwhile.
    - A rejected import shows "Couldn't add this game. Try again." on that row only, and `onPicked` isn't called.
    - Empty games and not loading renders nothing.
  - `GameGrid` (fetch stubbed: local search returns `totalCount: 0`):
    - With `filters = { search: 'zelda' }`, the IGDB search is requested.
    - With `filters = { search: 'zelda', genres: ['g1'] }`, it isn't requested.
    - On page 2, it isn't requested.
- [ ] **Step 2:** Run `npm test -- --run src/components/IgdbResults src/components/videogames/GameGrid`. Expected: FAIL.
- [ ] **Step 3: Implement**
  - `IgdbResults`: a `<section aria-labelledby>`, a condensed heading like the grid's, a muted line, and a `<ul>` of full-width row buttons. Each row has a 45×64 cover (the same plain placeholder `GameCard` uses when there's no cover), the name and a muted year. A small spinner replaces the year while importing. Follow the Global Constraints' visual direction.
  - `GameGrid`: `enabled` = search is set, no genres, platforms or companies, rating and year bounds unset, and `pagination.pageNumber === 1`. `localTotal` = `loading ? null : pagination.totalCount`. Render `IgdbResults` after the grid, or after the "No games match" block. `onPicked` = `openGame`.
  - `ListDetailPage`: take `totalCount` from the search response (the box uses `pageSize=10`). Render `IgdbResults` under the local results, with `onPicked={(g) => addGameToList(g.id)}`. When local results are empty and IGDB has games, replace the "No games match" line with the section.
- [ ] **Step 4:** Run `npm test -- --run`, then `npm run build`. Expected: all PASS, build clean.
- [ ] **Step 5:** Check it in the browser preview with the backend running: search "Zelda" and see local results only. Search an obscure title (e.g. "Clockwork Aquario"): the section appears, picking it opens the dialog, and searching again shows it as a local result. Do the same in a list's add box. Take a screenshot of each.
- [ ] **Step 6:** Commit: `IGDB fallback: results section on games page and list search`.
