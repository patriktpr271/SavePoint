# Xbox library tab — design

Status: draft, 2026-12-06. Follows the PlayStation tab (`2026-12-06-playstation-library-design.md`), which shipped in v1.0.10–v1.0.12.

## Intent

SavePoint gets one tab per gaming platform. Steam and PlayStation are live; Xbox is the third big platform. A player links their gamertag and sees the Xbox games they've played, their achievement progress and Gamerscore, and each game's achievement list inside its details window. Games are matched to the SavePoint catalogue, and games the catalogue is missing are imported from IGDB, as PlayStation does since v1.0.12.

Success: a player types their gamertag, sees their Xbox games within a minute, opens a game and sees its achievements, and the site stays inside OpenXBL's free tier.

## Goals

- Route `/xbox`, nav entry "Xbox" next to "PlayStation". Visible signed out with the same blurred teaser and "Sign in to connect" as the other two tabs; linking and every `api/xbox` call need sign-in.
- Link by gamertag. Show gamertag, avatar and Gamerscore.
- Library: every title in the player's Xbox title history (Xbox One, Series X|S, Xbox 360 back-compat, and PC titles on the Xbox network), with achievement progress (earned/total achievements, earned/total Gamerscore, %), last played, and playtime when OpenXBL gives it.
- Sorting `?sort=recent|playtime|achievements|name`, same control as PlayStation.
- Details window: "Your Xbox achievements" section, fetched live: name, description, Gamerscore, unlocked or not, unlock time, rarity when given. Secret achievements show as "Secret achievement" until unlocked.
- Background import on link and on "Refresh" (once per 10 minutes per user); unlinking deletes the stored library.
- After each import, a background job imports unmatched games from IGDB (store id when available, then exact name among Xbox platforms), reusing the PlayStation code path.

## Non-goals

- No Microsoft account sign-in for players (OpenXBL documents no such flow for third parties).
- No friends, presence, clips, screenshots, store, purchases or launching games.
- No ownership proof for gamertags (same as PlayStation; can be added later with a code in the Xbox bio).
- No paid OpenXBL plan for now.

## Anti-goals

- Never ask a player for a Microsoft password, token or cookie.
- Never print, log or expose the OpenXBL key; it lives only in `.env`.
- Never spend requests per page view: the library page reads SavePoint's database; only opening a game's achievements calls OpenXBL, and that is cached.
- Never let imports use up the hour so that achievement views fail for everyone.
- Follow the design rules (graphite theme, ink buttons, no pills, gradients or emoji, text counts) and don't copy Steam or PlayStation wording where Xbox has its own terms (achievements, Gamerscore).

## Constraints

- **OpenXBL** (`https://api.xbl.io`, header `X-Authorization: <key>`), a third-party API over Xbox Live. Free tier: **150 requests per hour for the whole site**; every request counts, errors included; over the limit returns 429; responses carry `X-RateLimit-Remaining`. Its terms forbid sharing or reselling the key; the thesis should state that this is a third-party service, not Microsoft's.
- Key in `.env` as `OPENXBL_API_KEY` → compose `Xbox__ApiKey=${OPENXBL_API_KEY}` → `XboxOptions.ApiKey`. Missing key: the tab says Xbox import isn't available, as PlayStation does.
- Only data the player's Xbox privacy settings make visible to others can be read. If the title history or achievements are hidden, the tab says which setting to change.
- Endpoint paths and field names below come from OpenXBL's site and community clients; their full reference renders only in a browser. **The first build task verifies each endpoint with a real key** and records sample responses (with the gamertag/XUID of a public test profile, never the key) as test fixtures.
- Stack and process as before: Hangfire "import" queue, EF Core on PostgreSQL with a backward-compatible migration, execution-strategy-safe transactions, `-warnaserror` Release build, tests on SQLite.
- CSP `img-src` must allow Xbox image hosts (expected `*.xboxlive.com`, `store-images.s-microsoft.com`; confirm from real responses). Report-only for now; listed in `docs/homeserver.md`.

## Approaches considered

1. **Same as PlayStation (chosen).** Stored library from a background import, live per-game achievements with a cache. Fits the free tier because page views cost nothing; reuses the PlayStation import, matching, IGDB lookups and signed-out view.
2. Live only, nothing stored. Simpler, but every visit spends requests and catalogue matching can't run in the background. Rejected: a few visitors could empty the hour.
3. Store everything, achievements included. One request per game at import; a 200-game library would use the whole hour. Rejected on the free tier.

## Request budget

A singleton `XboxRequestBudget` tracks the requests left this hour, from `X-RateLimit-Remaining` on each response (falling back to its own count when the header is missing), and resets on the hour.

- Imports run only while more than **40** requests remain; otherwise the job reschedules itself for after the reset (not a failure, no Hangfire retry spend).
- Linking and achievement views may use the last 40.
- At 0, or on a 429, everything answers "Xbox is busy, try again in N minutes" until the reset.

## OpenXBL client

`Services/Xbox/XboxClient.cs` behind `IXboxClient`, typed `HttpClient`, same result shape as `PsnResult<T>` (`Ok`, `NotFound`, `Private`, `RateLimited`, `Unavailable`).

Expected calls (to verify in task 1):
- Gamertag → profile: `GET /v2/search/{gamertag}` or `/v2/friends/search?gt=` → XUID, gamertag, avatar, Gamerscore.
- Title history: `GET /v2/player/titleHistory/{xuid}` → titleId, name, image, devices, achievement summary, last played; any store id field (productId/bigId) is kept for matching.
- Achievements for one title: `GET /v2/achievements/player/{xuid}/{titleId}` → per achievement: name, description(s), Gamerscore, progress state, unlock time, rarity, secret flag.
- Playtime, if not in title history: a stats call per title is too costly on the free tier, so playtime is **left out** unless title history includes it.

Errors: 401/403 on our key → `Unavailable` and a log line "OpenXBL key rejected" (no key in logs); privacy-blocked → `Private`; unknown gamertag → `NotFound`; 429 → `RateLimited`.

## Data

- `ApplicationUser`: `XboxXuid` (max 20, indexed, not unique), `XboxGamertag` (max 20), `XboxAvatarUrl`, `XboxGamerscore`, `XboxLastImportAt`, `XboxHistoryVisible`.
- `XboxLibraryGame`: `UserId`, `TitleId` (unique per user), `GameId?` (SetNull), `Name`, `ImageUrl`, `Platforms` (text, e.g. "Xbox Series X|S, PC"), `EarnedAchievements`, `TotalAchievements`, `EarnedGamerscore`, `TotalGamerscore`, `ProgressPercent`, `LastPlayedAt`, `PlaytimeMinutes?`, `StoreProductId?`. Cascade on user delete.
- `GameXboxProduct` (`GameId`, `ProductId`): store ids from IGDB, like `GamePsnTitle`. IGDB's Xbox store source id is to be confirmed in task 1 (expected "Xbox Marketplace" / "Microsoft").

## Matching

First hit wins, same order and helpers as PlayStation:
1. Store product id → `GameXboxProduct` (plus an IGDB lookup for unknown ids at import, like `LinkPsnTitleIdsAsync`).
2. Normalised name among catalogue games on an Xbox platform (exact only).
3. Otherwise unmatched, and the missing-games job tries IGDB: by store id, then exact name among Xbox One / Series X|S / Xbox 360 / PC games. `PsnNames.Normalise` and `PsnNameMatch.Pick` are generalised into a shared helper rather than copied.

## Endpoints and jobs

- `GET api/xbox` — link status.
- `POST api/xbox/link {gamertag}` — 404 unknown, 409 when title history is private, 503 unavailable or busy. Queues the import.
- `DELETE api/xbox/link` — unlink and delete the stored library.
- `POST api/xbox/import` — at most once per 10 minutes per user (same throttle as PlayStation, not bypassable).
- `GET api/xbox/library` — cards.
- `GET api/xbox/games/{gameId}` — achievements for the player's titles behind that catalogue game, cached 10 minutes per user and title; `inLibrary: false` when not linked or not owned.
- `IXboxLibraryService.ImportAsync(userId)` and `ImportMissingGamesAsync(userId)` on the "import" queue; the account guard and execution-strategy transaction from PlayStation's repository apply.

## Frontend

`src/lib/xboxApi.ts`, `src/pages/XboxLibraryPage.tsx`, `src/components/XboxAchievementsSection.tsx`, reusing `BlurredCoversBackdrop`, `SignInToConnect`, the sort control and `formatHours`. Header: gamertag, avatar, Gamerscore, "N games · M in the catalogue", Refresh. Cards: cover (catalogue cover when matched, else Xbox image), name, "65% achievements" or "No achievements", playtime when known; unmatched cards don't open. The details window shows "Your Xbox achievements" for signed-in, linked owners.

## Testing

- Client: fixture responses through a fake `HttpMessageHandler`; error mapping; budget behaviour (reserve, header parsing, reset, 429).
- Service: link outcomes, import guard and throttle, matching order, missing-games job, budget-deferred import.
- Repository: replace under a retrying execution strategy, account guard, unlink.
- Frontend: page states (signed out, unlinked, private, importing, linked, busy) and the achievements section.
- No real key in tests or fixtures.

## Calls settled after the builder check

- **Request cost.** The client supports paged title history. The import checks the budget before **every** request, not only at the start; if it drops under the reserve mid-import, the job stops without writing and reschedules after the reset. Linking costs 1 request (profile); the import costs the history pages, plus IGDB calls, which don't count.
- **Budget after a restart.** Kept in memory only. After a restart the budget is "unknown": imports wait until one OpenXBL response (from a link or an achievements view) has set it from `X-RateLimit-Remaining`. If the header never comes, the budget counts locally from 150 at the top of each hour.
- **Private achievements.** Per title: `GET api/xbox/games/{gameId}` returns each of the player's titles with either its achievements or `hidden: true`, and the section says to allow "Others can see your game and app history" in Xbox privacy settings.
- **Relink, unlink and running imports.** Same as PlayStation: the repository guard writes only if the user's stored XUID still equals the one the import read; unlinking clears the link first, so a running import writes nothing; link and Refresh share the 10-minute import throttle.
- **Platforms.** Device values map to display names: `XboxSeries` → "Xbox Series X|S", `XboxOne` → "Xbox One", `Xbox360` → "Xbox 360", `PC`/`Win32` → "PC"; unknown values are dropped. Name matching accepts catalogue games on any of Xbox, Xbox 360, Xbox One, Xbox Series X|S or PC (Microsoft Windows). The mapping is checked against the task 1 fixtures.

## Left to the builder

Exact endpoint paths and field names (task 1), IGDB's Xbox source id, cache durations within the limits above, card layout details within the design rules, and how the budget handles a missing `X-RateLimit-Remaining` header.
