# PlayStation library — design

Date: 2026-12-06 · Status: approved 2026-12-06

## Intent

SavePoint already has a "Steam library" tab: a user links Steam, their owned games are imported and matched
to the IGDB catalogue, and the tab shows playtime, recently played and achievements, sortable. The user wants
the same kind of thing for the other big platforms, **one tab per platform, not identical to Steam: each shows
what that platform can give**. PlayStation is the first. Xbox, GOG and Epic were looked at and left for later.

Success: a SavePoint user types their PSN name on a new "PlayStation" tab and sees their trophy profile and
their PlayStation games, with trophy progress and (for PS4/PS5) playtime, matched to SavePoint's catalogue
where possible, and can open a game to see its trophy list.

## Goals

- New "PlayStation" tab (route `/playstation`, nav link next to "Steam library"). Added 2026-12-06: the
  "Steam library" and "PlayStation" tabs are visible to signed-out visitors too, showing the blurred teaser
  with a "Sign in to connect" button; linking and every `api/steam` / `api/psn` call still require sign-in.
- Link by PSN online ID (no Sony sign-in for users; Sony offers none to third parties).
- Trophy profile: avatar, online ID, trophy level, platinum/gold/silver/bronze counts.
- Games: every game with trophies, plus played PS4/PS5 games without trophies; trophy %, platinum earned,
  playtime and last played where PSN gives them.
- "Recently played" row and sorting: recent, playtime, trophy % completed, name (same as the Steam tab).
- Game details window: "Your PlayStation trophies" section with the trophy list, earned dates and rarity.
- Import as a background job, re-runnable with "Refresh"; unlink clears everything.

## Non-goals

- No launching games (PlayStation has no `steam://` equivalent for a browser).
- No friends, presence, store prices or purchase history.
- No adding unmatched PlayStation games to the catalogue (PSN has no store-details API like Steam's
  `appdetails`). Unmatched games are still shown on the tab with PSN's own name and icon.
- No other platforms in this piece of work.

## Anti-goals (would make this a failure even if it works)

- Asking users for their Sony password, NPSSO or any other Sony secret.
- The server token or any Sony token ever appearing in logs, API responses or the frontend.
- One user's lookup burning the token so hard that PSN blocks it for everyone (no unbounded loops, no
  per-page-view calls to PSN).
- The tab looking like a copy-pasted Steam tab with Steam wording; and the usual design rules
  (graphite theme, ink buttons, no pills/gradients/emoji — see the "avoid AI-looking design" direction).

## Constraints

- **Unofficial API.** Sony publishes no API for this. We use the same endpoints as the open-source
  `psn-api` (JS) and `PSNAWP` (Python) libraries, written by hand in C# (`HttpClient`), since no .NET library
  exists. Sony can change them without notice; every failure must degrade to a clear "PlayStation is
  unavailable right now" state, never a crash. The thesis should state this openly.
- **One server-side Sony account.** All lookups use one NPSSO token belonging to the site owner, configured
  like the Steam key: `.env` `PSN_NPSSO` → compose `Psn__Npsso` → `PsnOptions.Npsso`. It is exchanged for an
  access token (~1 h) and refresh token (~2 months); the owner must paste a fresh NPSSO roughly every
  2 months. When missing or expired, the tab says import isn't available on this server (like Steam's
  "not set up yet"), and the server logs a warning without the token.
- **Only public data.** Lookups work only if the user's PSN privacy allows trophies (and gaming history for
  playtime) to be seen by "Anyone". The tab explains which setting to change when data is hidden.
- Existing stack and conventions: Hangfire "import" queue, EF Core migrations on PostgreSQL (backward
  compatible), DataProtection, CI builds with `-warnaserror`, Release build before every tag.
- CSP `img-src` on the home server will need PSN image hosts (`*.playstation.net`, `*.playstation.com`)
  — same as the pending Steam addition; currently report-only.

## Approaches considered

1. **Same pattern as Steam — chosen.** Import job stores one row per game (trophy %, counts, playtime,
   last played, match to the catalogue); the tab reads SavePoint's database, so it is fast and sortable; the
   full trophy list for one game is fetched live when its details window opens. Reuses the Steam
   architecture and UI pieces; costs a library table, matching code and a job.
2. **Live view, nothing stored.** Every tab view proxies to PSN. Less code, but slow, every view spends the
   shared token's requests, no catalogue link, weak sorting. Rejected.

Also rejected earlier: GOG (would mean borrowing GOG Galaxy's own client credentials), Epic and Nintendo
(no API), Xbox (possible via OpenXBL; later, maybe).

## Decisions

- **Linking without verification — my call, user can overrule.** The user types a PSN online ID; the
  server resolves it to an account ID and stores both. No proof of ownership: only public data is shown, and
  only on the linker's own tab. One PSN account may be linked by more than one SavePoint user (no unique
  index), so nobody can "squat" a name. If proof is wanted later: ask the user to paste a short code into
  their PSN "About me" and check it via the profile endpoint.
- **Tab is private to its owner** like the Steam tab (nothing about PSN on public profiles).
- **Unmatched games are shown, not imported.** They appear in the grid with PSN's name and icon, are not
  clickable into the catalogue details window, and are counted in the header ("62 games · 48 in the
  catalogue").

## How it works

### PSN client (Host, `Services/Psn/PsnClient.cs`, behind `IPsnClient` in BusinessLogic)

Endpoints (as used by `psn-api`; the builder verifies exact shapes against that library's source):

- Auth: GET `ca.account.sony.com/api/authz/v3/oauth/authorize` with cookie `npsso=…` → code in the
  `Location` header; POST `…/oauth/token` → access + refresh tokens. Cache the access token in memory,
  refresh with the refresh token, fall back to the NPSSO when the refresh fails.
- Resolve online ID → account ID, avatar, about-me: user profile endpoint by online ID
  (`getProfileFromUserName` in psn-api).
- Trophy profile: `m.np.playstation.com/api/trophy/v1/users/{accountId}/trophySummary`.
- Trophy titles: `…/trophy/v1/users/{accountId}/trophyTitles` (paged) → `npCommunicationId`,
  `npServiceName` (`trophy` PS3/PS4/Vita, `trophy2` PS5), name, icon, platform, progress %, earned and
  defined counts per grade, last updated.
- Played games: `m.np.playstation.com/api/gamelist/v2/users/{accountId}/titles` (paged) → `titleId`
  (e.g. `CUSA12345`, `PPSA01234`), name, image, `playDuration` (ISO 8601), `lastPlayedDateTime`,
  `concept.id`. PS4/PS5 only.
- Map title IDs to trophy titles: `…/trophy/v1/users/{accountId}/titles/trophyTitles?npTitleIds=…`
  (batches of ≤5).
- One game's trophies: definitions `…/npCommunicationIds/{id}/trophyGroups/all/trophies` + the user's
  earned state `…/users/{accountId}/npCommunicationIds/{id}/trophyGroups/all/trophies` (includes earned
  rate %).

Error mapping like Steam's: private data → `Private`, unknown user → `NotFound`, 401/403 on our token →
`Unavailable` (+ log "PSN token expired"), 429 → `RateLimited` (job retries later).

### Data

- `ApplicationUser`: `PsnAccountId` (string, max 32, indexed, not unique), `PsnOnlineId` (max 16),
  `PsnLastImportAt`.
- New `PsnLibraryGame`, **one row per trophy list** (`NpCommunicationId`), or per played title that has no
  trophy list: `UserId`, `GameId?` (null when unmatched), `NpCommunicationId?`, `Name`, `IconUrl`,
  `Platform` (PS3/PS4/PS5/Vita), `NpServiceName?`, `TrophyProgress?` (0–100), `EarnedPlatinum/Gold/Silver/Bronze?`,
  `DefinedPlatinum/Gold/Silver/Bronze?`, `PlaytimeMinutes?`, `LastPlayedAt?`. Unique on
  (UserId, NpCommunicationId) where not null. Cascade on user; `SetNull` on game. Trophy and playtime
  fields are all optional because either half of the profile can be private.
- New child `PsnLibraryTitle` (`PsnLibraryGameId`, `UserId`, `TitleId`): the PS4/PS5 title IDs of a row.
  One trophy list can cover several title IDs (cross-gen, regional versions); PS3/Vita rows have none.
  Unique on (UserId, TitleId). Playtime of a row = sum over its titles; last played = latest.
- Trophy profile is not stored as columns; store the last summary as JSON on the user or recompute from
  rows — builder's choice (summary includes trophy level, which rows can't give, so a small JSON column or
  extra user columns is fine).

### Matching to the catalogue

In order, stop at the first hit:

1. **Title ID in IGDB's PlayStation Store external IDs.** Store product IDs look like
   `UP9000-CUSA00552_00-…`; the `CUSA…`/`PPSA…` part is the title ID. Query IGDB `external_games` for the
   PlayStation Store source(s) (look up the source ids from IGDB's `external_game_sources`) and store a
   `PsnTitleIds` lookup per game, mirroring how `Game.SteamAppId` is handled (backfill job + per-import
   lookup for missing ones).
2. **Name + platform.** Normalised name (lower-case, strip ™®©, "PS4/PS5 edition", trademark punctuation)
   equals a catalogue game's normalised name and that game lists a PlayStation platform. Only exact
   normalised matches; no fuzzy matching (a wrong match is worse than an unmatched game).
3. Otherwise unmatched.

**Cards (my call).** Rows are grouped when read: rows matched to the same catalogue game become **one card**
(PS4 + PS5 versions with separate trophy lists), showing the better trophy progress, summed playtime, latest
last played. Unmatched rows stay one card each; versions sharing one trophy list are already one row. Header
counts are cards ("62 games · 48 in the catalogue").

### Jobs and endpoints

- `POST api/psn/link {onlineId}` → resolve, store IDs, enqueue import; 404 unknown name, 503 when PSN is
  unavailable on this server. **Partly private profiles (my call):** trophies and game history have separate
  PSN privacy settings. Linking fails (409, naming both settings) only when both are hidden; otherwise import
  what is visible and show a notice on the tab: trophies hidden → no trophy fields, "trophies" sort hidden;
  game history hidden → no playtime, "Recently played" row and "playtime" sort hidden, recent sort uses
  trophy "last updated". Status returns `trophiesVisible` and `historyVisible`.
- `DELETE api/psn/link` → clear IDs and rows.
- `GET api/psn` → status (linked, online ID, avatar, trophy profile, last import, import available).
- `POST api/psn/import` → enqueue a refresh; at most once per 10 minutes per user.
- `GET api/psn/library` → rows with matched game cards.
- `GET api/psn/games/{gameId}` → trophy lists for a catalogue game: **every trophy list of the user's rows
  matched to that game**, each labelled with its platform, PS5 first (my call) (live call, cached ~10 min per user per
  title in memory), `inLibrary: false` when not linked or not owned. Unmatched games have no details window.
- Import job (`IPsnLibraryService.ImportAsync(userId)`, "import" queue): fetch trophy titles + played games,
  join by title ID, match, upsert rows, delete rows no longer returned, set `PsnLastImportAt`. Hard cap on
  pages and a short delay between PSN calls.

### Frontend

- `src/lib/psnApi.ts`, `src/pages/PlayStationLibraryPage.tsx`, `src/components/PsnTrophiesSection.tsx`.
- Not linked: same blurred-covers backdrop as the Steam tab with a panel: input "PSN online ID", "Find my
  profile" button, one line on the privacy setting needed.
- Linked: header with avatar, online ID, trophy level and four grade counts (text, not coloured badges),
  "Refresh" and "Unlink"; "Recently played" row (PS4/PS5 only); "All games" grid with sort select
  (`?sort=recent|playtime|trophies|name`); card detail e.g. "41 h played · 72% trophies · Platinum".
  Unmatched games use PSN's icon (square) on a neutral card without the catalogue link.
- Game details window: "Your PlayStation trophies" when linked and owned, next to (not instead of) the
  Steam section; list sorted earned-first, newest first, then by rarity; hidden unearned trophies show
  "Hidden trophy".

## Testing

- Unit tests for matching (title-ID hit, name+platform hit, no fuzzy match, PS4+PS5 merge), import upsert
  and delete, error mapping.
- Client tests with a fake `HttpMessageHandler` and recorded-shape JSON (like `SteamClientTests`).
- No test ever uses a real NPSSO; nothing in CI calls Sony.
- Browser check of the tab and details window against a local mock, as with Steam.

## Left to the builder

- Exact endpoint paths, query parameters and JSON field names (verify against `psn-api` source).
- Where the trophy-profile summary lives (JSON column vs. user columns).
- Page sizes, delays and caps for PSN calls; cache implementation for the per-game trophy list.
- Name normalisation details within the "exact match only" rule.
- Card layout details within the existing design direction.
