# Wider catalogue and IGDB search fallback: design

Date: 2026-12-12

## Intent

SavePoint's catalogue holds only games that pass `IgdbGameFilter` (about 11,700 on IGDB today). People search for games that aren't there and find nothing, and on a list they can't add them at all. Syncing all of IGDB (284,000 full games with a cover) would mostly add games nobody has rated, and would make browsing and search worse.

So:

1. **Widen the catalogue** to every full game with at least one rating or one hype (about 42,700 games, 3.6× today).
2. **Reach the rest on demand**: when a search finds few games, also show matching IGDB games that aren't in SavePoint, and import one when someone picks it.

Counts measured on 2026-12-12 with the homeserver's IGDB credentials:

| Filter | IGDB games |
|---|---:|
| Everything | 393,739 |
| Full-game types, not an edition, with a cover | 284,227 |
| ...and at least 1 rating or 1 hype (**new catalogue filter**) | 42,704 |
| ...and at least 10 ratings or 10 hypes (current filter) | 11,719 |

## Goals

- The weekly and full syncs import games with `total_rating_count >= 1 | hypes >= 1` (still: own-game types, not an edition, has a cover).
- On the games page and in a list's "add a game" box, a search that finds fewer than 5 local games also shows up to 10 IGDB matches that aren't in SavePoint.
- Picking one imports it (or finds it, if someone already did) and then behaves like picking a local game: the game dialog opens on the games page, and the game is added in the list box.
- Logged-out visitors can do both (decided by the user).

## Non-goals

- No change to how local search ranks or to browse sorting.
- Games imported on demand are not kept up to date by the incremental sync (same as Steam/PSN library imports today).
- No admin moderation of on-demand imports.

## Anti-goals (a failure even if it works)

- Anonymous traffic slowing the site, starving the sync jobs, or using up the IGDB quota (4 requests/second, shared).
- Visitors importing DLC, bundles, mods, ports or editions.
- Local search getting slower: it must never wait on IGDB.
- UI that looks AI-generated (see the 2026-12-02 frontend direction: no pills, gradients, blur, all-caps eyebrows, dashed placeholder boxes).

## Approaches

- **A. Merge on the server.** `GET /api/game` asks IGDB itself when local results are few. Little frontend work, but every sparse search, including each debounced keystroke in the list box, waits on IGDB.
- **B. Separate endpoints, called only when needed (chosen).** Local search is unchanged. When it returns fewer than 5 games, the frontend calls a new IGDB search endpoint. Picking a result calls a new import endpoint. The IGDB part gets its own limits and cache. Costs two endpoints and more frontend work.
- **C. Auto-import during search.** Ruled out: any logged-out visitor typing would write games into the database.

The user chose B.

## Design

### 1. Catalogue filter

- `IgdbGameFilter.MinRatingCount` and `MinHypes` go from 10 to 1. `Condition` is otherwise unchanged. Incremental and full syncs both use it, so nothing else changes in the import code.
- `docs/homeserver.md` (step 2 of the first-run list) describes the new filter.
- After deploying, the admin triggers `biannual-full-sync` once from Hangfire. It skips games already in the database, so it adds only the ~31,000 new ones (about 125 batches, roughly 10 minutes).

### 2. On-demand filter

A second condition for games visitors pick by name: own-game types (`IgdbGameFilter.IncludedGameTypes`) and `version_parent = null`. No cover or rating requirement, since someone asked for this game by name. It lives next to `IgdbGameFilter.Condition`, for example `IgdbGameFilter.OnDemandCondition`.

### 3. IGDB search (backend)

`GET /api/game/igdb-search?q=<term>`, anonymous.

- `q` is trimmed. It must be 3–100 characters, otherwise 400.
- The IGDB query is `search "<term>"; fields id,name,cover.url,first_release_date; where <OnDemandCondition>; limit 20;`. Quotes and backslashes in the term are replaced the way `ImportPsnGamesByNamesAsync` already does.
- Results whose IGDB id is already in the database are dropped (`GetExistingExternalIdsAsync`), then at most 10 are returned in IGDB's order.
- Response: `[{ igdbId, name, coverUrl, releaseYear }]`. `coverUrl` is the small cover size (`IgdbImageUrl`), or null. `releaseYear` is null if unknown.
- **Cache:** the raw IGDB response is kept in `IMemoryCache` for 1 hour, keyed by the lower-cased trimmed term, with a size per entry and an overall size limit (the container has 640 MB). The "already in the database" filter runs on every request, so it reflects new imports. The endpoint is excluded from the class-level `[OutputCache]` policy, so a stale list isn't served for a minute after an import.
- **If IGDB fails or returns 429:** no backoff loop (unlike the sync's `WithRetry`). Return 503 with a short message. The frontend just shows nothing extra.

### 4. Import (backend)

`POST /api/game/igdb/{igdbId:long}/import`, anonymous.

- If a game with that `ExternalId` exists, return `200 { id }` with its SavePoint id.
- Otherwise fetch it from IGDB with the import service's `GAME_FIELDS` and `where id = <igdbId> & <OnDemandCondition>`. No result means `404` (not on IGDB, or a DLC/edition/etc.).
- Build and save it through the same code the library imports use (`CreateGameEntity`, then popularity for that one game), and return `200 { id }`.
- **Two visitors importing the same game at once:** the unique index on `ExternalId` rejects the second insert. Catch that, look the game up by `ExternalId`, and return its id.
- **Reference data:** the library import path loads every genre, platform and company (`LoadReferenceDataAsync`). That's too heavy for an anonymous request. Load only the genres, platforms and companies this one game references, by IGDB id. Related rows whose IGDB id isn't in the database are skipped, as today.
- The import does not take the exclusive games-import lock the Hangfire jobs use. It's one insert, and the unique index handles races with a running sync.
- Each import is logged with the IGDB id and name (no IP address).

### 5. Limits (backend)

New rate-limit policies next to `SearchRateLimitPolicy` in `HostingConfiguration`, with settings in `RateLimit:*` like the existing ones:

- **Per client** (`ClientKey`): 20 IGDB searches and 10 imports a minute (fixed window).
- **Global concurrency** over both endpoints together: 2 at a time, queue 4, the rest get 429. Two concurrent on-demand calls plus the sync stay roughly within IGDB's 4/second. A cached search still takes a slot, but returns quickly.

- **Global daily cap** on imports: 500 a day for everyone together (`RateLimit:IgdbImportsPerDay`). Past it, the import endpoint returns 429 and the frontend shows the row's error message. This bounds what a scripted visitor spread over many IPs can add. *(Claude's call: the per-IP limit alone would allow about 14,000 imports a day per IP.)*

The global per-IP token bucket applies as well, as for every request.

An import makes up to 4 IGDB requests (the game plus 3 popularity types), all inside one concurrency slot.

### 6. Frontend

**Shared hook:** `useIgdbFallback(term, localTotal, enabled)`. When `enabled`, the trimmed term is at least 3 characters and `localTotal < 5`, it calls the search endpoint (cancelling the previous call when the term changes) and returns `{ results, loading, failed }`. It also exposes `importGame(igdbId)`, which POSTs and returns the SavePoint id, or throws.

**Shared component:** `IgdbResults`, a section placed under the local results:

- Heading: "Not in SavePoint yet". One muted line below: "From IGDB. Picking one adds it to SavePoint."
- A compact list of rows: small cover (or the plain placeholder `GameCard` already uses), name, year. Not full game cards, so they don't look like catalogue games.
- While a row imports, it shows a small spinner and the other rows are disabled. If the import fails, an inline message appears on that row: "Couldn't add this game. Try again."
- While searching: one quiet "Searching IGDB…" line. If the search fails or returns nothing, the section isn't shown.
- Follows the 2026-12-02 visual direction.

**Games page (`GameGrid`):** enabled only when the search box is the only active filter. Genre, platform, company, rating and year filters can't apply to IGDB results, and showing them anyway would look like a broken filter. Shown on page 1 only. With zero local results, the existing "No games match" message stays and the IGDB section follows it. Picking a result imports it, then calls `openGame` with the returned id, name and cover.

**List box (`ListDetailPage`):** same rules. Picking a result imports it, then calls the existing `addGameToList(id)`. The list box already requires being signed in as the owner, so nothing changes there.

### 7. Tests

- Unit tests: the new filter values and on-demand condition string; search drops games already in the database and uses the cache; import returns the existing id, returns null for a game not on IGDB or not allowed, and recovers from the unique-index race.
- Integration tests in `SavePoint.IntegrationTests` with IGDB faked: endpoint validation (term length, 404, 503), anonymous access, and that the import creates exactly one game.
- Frontend: a test for the hook's enable rules (term length, local count, other filters), if the existing test setup reaches hooks.

## Calls made by Claude (not discussed)

- The fallback threshold (fewer than 5 local results) and the maximum of 10 IGDB results.
- Games picked on demand need no cover or rating, only the right game type and not an edition.
- On the games page, the fallback only runs when search is the only active filter, and only on page 1.
- The limits: 20 searches and 10 imports a minute per client, 2 at a time globally, 500 imports a day globally.
- IGDB search results are cached for 1 hour. IGDB failures give 503 with no retries.
- A unique-index violation (PostgreSQL 23505) during import means "someone else just imported it": look the game up and return its id.
- The game passed to `openGame` after an import uses the returned id, name and cover, with rating 0 and the release date if known. The dialog loads the rest.

## Left to the builder

- Exact class and method names, and whether the search logic lives in `IGDBImportService` or a new service next to it.
- How to fake `IGDBClient` in tests (follow the existing tests).
- The cache's size units and limits, within the 640 MB container.
- Markup and classes for `IgdbResults`, within the visual direction above.
