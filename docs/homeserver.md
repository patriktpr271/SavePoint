# Running SavePoint on the home server

SavePoint is a public game tracker: anyone can browse, sign up, save games to *Want to play* / *Finished*, make lists and write reviews. On the home server it runs as **one app container** (ASP.NET Core API + the built React frontend) and **one PostgreSQL container** on an internal network.

This file describes how SavePoint runs on the home server, with the exact blocks used there. The homeserver repo (`~/homeserver`) is the source of truth; this file was last aligned with it on 2026-12-04 (homeserver commit `cb129ac`).

## Hand-back summary

| # | Item | Value |
|---|------|-------|
| 1 | Repository / image | `github.com/patriktpr271/SavePoint`. The server runs the published image `ghcr.io/patriktpr271/savepoint:stable` (public package, linux/amd64), built by the release workflow from a `v*` git tag. A copy of the repo at `~/apps/savepoint` is only used for these docs. |
| 2 | Login option | **C: the app's own accounts.** Public sign-up, no Authelia in front of the site. Admin area (`/admin`, `/api/admin/*`) and `/hangfire` are reachable only from the home network or VPN (Caddy rule, see below). |
| 3 | Proposed subdomain | `savepoint.homemig.duckdns.org` (chosen by Patrik) |
| 4 | Port / listen variable | Container listens on `8080` (`ASPNETCORE_URLS=http://+:8080`), published as **`127.0.0.1:8084`**. Bridge network, not host network (it must join the database's internal network). Check 8084 is free: `ss -tln \| grep 8084`. |
| 5 | Environment variables | See [Environment variables](#environment-variables). Secrets: `SAVEPOINT_DB_PASSWORD`, `IGDB_CLIENT_ID`, `IGDB_CLIENT_SECRET`, `SAVEPOINT_ADMIN_PASSWORD`, `SAVEPOINT_SMTP_USERNAME`, `SAVEPOINT_SMTP_PASSWORD`. |
| 6 | Data folders | `savepoint-data/` (app, `/data`): only the sign-in encryption keys, a few KB. `savepoint-db/` (PostgreSQL): all app data, roughly 100–300 MB after a full IGDB import (~25k games). Back up both; the database with `pg_dump` (see below). |
| 7 | Extra container | `postgres:17.11-alpine`, `mem_limit: 256m` (about 50 MB idle). App `mem_limit: 640m` (about 100 MB idle, more during imports). |
| 8 | Health endpoint | `GET /healthz` (no login; checks the database). Image health check: `dotnet SavePoint.Host.dll healthcheck` (built in; the image has no shell). |
| 9 | Outgoing traffic | App → `api.igdb.com` and `id.twitch.tv` (HTTPS) for the game import. Visitors' browsers load cover images from `images.igdb.com` directly. No access to other services on the server. The database has no internet access. |

What the app already does for the briefing's requirements: non-root, works with `read_only: true` (writes only to `/tmp` and `/data`), configuration only from environment variables, trusts `X-Forwarded-*` only from configured proxies (`App__TrustedProxies`), logs to stdout without secrets, served at the root of its own subdomain.

Security for public sign-up (option C): passwords of 8+ characters with upper case, lower case and a digit; an account locks for 5 minutes after 5 wrong passwords; sign-in and sign-up limited to 10 requests per minute per client, every request to 300 per minute (bursts of 100), signed-in writes to 30 per minute per account, and at most 8 text searches running at once (HTTP 429 beyond that; a client is an IPv4 address or an IPv6 /64); state-changing API requests from other sites (including other `*.duckdns.org` subdomains) are refused (CSRF); sign-in cookie `__Host-SavePoint` is HttpOnly, Secure and SameSite=Lax; per-user limits of 100 lists and 2,000 games per list; the admin area and Hangfire dashboard need the in-app `Admin` role **and a sign-in with two-step sign-in** (authenticator app, turned on from the profile page; admins can't turn it off), and are blocked by Caddy outside the home network/VPN; admin actions (grant/remove admin, suspend, restore, delete) are kept in an audit log (admin area → Audit log); no admin account exists unless `SAVEPOINT_ADMIN_PASSWORD` is set.

Lists: privacy and content check. New lists, the built-in *Want to Play* and *Finished* included, are private; owners can make any list public (built-in lists from their list page: Edit → Public list; their name stays fixed). The `ListPrivacyAndModeration` migration made every existing built-in list private (custom lists kept their setting). List names and descriptions are checked on create and edit: first an English + Hungarian word list in the code (`BlockedWordFilter`: ignores case and accents, undoes simple leetspeak like `sh1t`, repeated letters and spelled-out letters), then, if `Moderation__OpenAiApiKey` is set, OpenAI's free moderation endpoint (blocks hate, harassment, sexual and self-harm-intent content; violence is allowed, game lists are full of it). A rejected text gets a 400 with a message the form shows. If the API is down, the text is saved after the word-list check and checked again later. The hourly Hangfire job `scan-list-content` checks up to 200 unchecked lists per run (all lists from before this release, then lists saved while the API was down) and only *flags* offending ones: admin area → Lists → **Flagged** shows the reason, and the admin deletes the list or clicks *Mark as fine* (audited). Nothing is hidden automatically. List text sent to OpenAI is not used for training by default (OpenAI API data policy); no user names or emails are sent.

Adult games. Games with sexual content are marked `IsAdult` and hidden by default. A game counts as adult if IGDB gives it the theme *Erotic* (id 42) or an ESRB *AO* rating, or (for games only Steam knows) Steam's store lists content descriptor 3 *Adult Only Sexual Content* or 4 *Frequent Nudity or Sexual Content*. Games rated 18+ for violence alone (PEGI 18, ESRB M, CERO Z, USK 18) are not adult. Anonymous visitors never see adult games; a signed-in user can turn on *Show adult games* on the profile page after confirming they are 18 or older (stored per account, `ShowAdultGames`). While it is off, adult games are left out of the catalogue, search, popular games, other users' lists (the list page says how many were hidden) and other users' reviews; owners always see their own lists and Steam/PlayStation libraries in full. Opening an adult game directly (`?game=<id>` link) shows a notice instead of the details: anonymous visitors are asked to sign in, signed-in users can show that one game anyway or turn the setting on. The API answers such requests with 403 and `errorCode: "ADULT_GAME_HIDDEN"`. The importers set the flag on new and updated games; it is never cleared automatically. The `AdultGameFilter` migration adds the two columns (both `false`), and the Hangfire job `manual-adult-flag-backfill` (queued once automatically after the update, like the other backfills) flags existing games: it asks IGDB about every catalogue game in batches of 500 (a few minutes) and re-reads Steam's store data for Steam-only games (1.6 s each). To un-flag a wrongly marked game: `docker exec -it savepoint-db psql -U savepoint -d savepoint -c "UPDATE \"Games\" SET \"IsAdult\" = false WHERE \"Id\" = '<game id>';"`.

Email (when `SAVEPOINT_SMTP_HOST` is set): new accounts must confirm their address before signing in, and accounts left unconfirmed for 48 hours are deleted by an hourly Hangfire job (`delete-unconfirmed-accounts`). "Forgot password" sends a one-hour reset link. Accounts that existed before this release count as confirmed. Each account gets at most one such email per 5 minutes. The links carry their token after `#`, so it never reaches the server or Caddy's access log. Without an SMTP host nothing is sent and sign-up works without confirmation.

## Environment variables

Names for `~/homeserver/.env.example` (values go only into `~/homeserver/.env`, `chmod 600`):

| Variable | Meaning | Example (fake) | Secret |
|---|---|---|---|
| `SAVEPOINT_DB_PASSWORD` | Password of the `savepoint` PostgreSQL user | `Xk3…long random…` | yes |
| `IGDB_CLIENT_ID` | Twitch developer app client ID, for the IGDB import | `abc123clientid` | yes |
| `IGDB_CLIENT_SECRET` | Twitch developer app client secret. The IGDB client fetches and renews its own access tokens from it. Config key `IGDB:ClientSecret` (the old key `IGDB:AccessToken` still works and holds the same value) | `xyz789secret` | yes |
| `SAVEPOINT_ADMIN_USERNAME` | In-app admin username, created on first start | `admin` | no |
| `SAVEPOINT_ADMIN_EMAIL` | In-app admin email | `admin@example.com` | no |
| `SAVEPOINT_ADMIN_PASSWORD` | In-app admin password; leave empty for no admin. **Remove it from `.env` and recreate the container once the admin exists**, so it doesn't stay readable via `docker inspect`. | (8+ chars, upper, lower, digit) | yes |
| `SAVEPOINT_PUBLIC_URL` | The site's public address, for the links in account emails. Required when email is configured | `https://savepoint.homemig.duckdns.org` | no |
| `SAVEPOINT_SMTP_HOST` | SMTP relay for account emails; empty = no email, no confirmation | `smtp-relay.brevo.com` | no |
| `SAVEPOINT_SMTP_PORT` | 587 (STARTTLS) or 465 (TLS) | `587` | no |
| `SAVEPOINT_SMTP_USERNAME` | Brevo SMTP login (Settings → SMTP & API → SMTP) | `9a1b2c001@smtp-brevo.com` | yes |
| `SAVEPOINT_SMTP_PASSWORD` | Brevo SMTP key (not the account password) | `xsmtpsib-…` | yes |
| `SAVEPOINT_EMAIL_FROM` | Sender address, verified in Brevo (Senders, domains & IPs) | `savepoint.noreply@gmail.com` | no |
| `OPENAI_MODERATION_KEY` | OpenAI API key for the free moderation endpoint (`omni-moderation-latest`) that checks list names and descriptions (see *Lists: privacy and content check* below). Mapped to `Moderation__OpenAiApiKey`; empty = only the built-in word list runs | `sk-…` | yes |
| `PSN_NPSSO` | NPSSO cookie of the PSN account SavePoint reads trophy data with (see *PlayStation library* below). Mapped to `Psn__Npsso`; empty = PlayStation import off | `(64 characters)` | yes |

Set by the compose file (not secrets): `ASPNETCORE_URLS`, `ConnectionStrings__DefaultConnection` (built from the DB password), `App__TrustedProxies`, `AllowedHosts`, `TZ`, and `App__PublicUrl` / `Email__*` from the variables above.

Emergency switch: `Auth__RequireAdminTwoFactor=false` opens the admin area without two-step sign-in (for when an admin lost both the phone and the recovery codes). Set it, sign in, fix the account, and remove it again.

Optional tuning (defaults in brackets): `RateLimit__AuthPerMinute` (10), `RateLimit__PerIpPerMinute` (300), `RateLimit__PerIpBurst` (100), `RateLimit__WritesPerUserPerMinute` (30), `RateLimit__SearchConcurrency` (8), `Database__MaxPoolSize` (30), `Database__CommandTimeoutSeconds` (60), `OutputCache__SizeLimitMb` (32), `Hangfire__WorkerCount` (2).

> The IGDB credentials and an Azure SQL password were committed to this public repo in the past. They were removed from the files, but they are still in git history: **rotate them** (new Twitch client secret) before use. Done on 2026-12-04.

## Server changes

### 1. Folders

**Debian (bash):**
```bash
mkdir -p ~/homeserver/savepoint-data ~/homeserver/savepoint-db ~/backups/savepoint
```

The image comes from GHCR (see [Updating](#7-updating)); no source checkout is needed to run it.

### 2. `docker-compose.yml` (homeserver repo)

```yaml
  # SavePoint (public game tracker). Image from GHCR, deployed by scripts/savepoint-update.sh.
  savepoint-db:
    container_name: savepoint-db
    image: postgres:17.11-alpine
    restart: unless-stopped
    environment:
      - TZ=Europe/Budapest
      - POSTGRES_DB=savepoint
      - POSTGRES_USER=savepoint
      - POSTGRES_PASSWORD=${SAVEPOINT_DB_PASSWORD}
    volumes:
      - ./savepoint-db:/var/lib/postgresql/data
    networks:
      - savepoint-db
    mem_limit: 256m
    cpus: 1.0
    pids_limit: 100
    security_opt:
      - no-new-privileges:true
    # The entrypoint starts as root, fixes data-folder ownership, then drops to the postgres user.
    cap_drop: [ALL]
    cap_add: [CHOWN, DAC_OVERRIDE, FOWNER, SETGID, SETUID]
    logging:
      driver: json-file
      options: { max-size: "10m", max-file: "3" }
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U savepoint -d savepoint"]
      interval: 10s
      timeout: 5s
      retries: 10

  savepoint:
    container_name: savepoint
    # Approved local tag: the update script retags each tested GHCR image as :local
    # (the previous one stays as :previous for rollback). Compose never pulls or builds it.
    image: homeserver-savepoint:local
    pull_policy: never
    restart: unless-stopped
    depends_on:
      savepoint-db:
        condition: service_healthy
    user: "1000:1000"
    read_only: true
    tmpfs:
      - /tmp
    mem_limit: 640m
    cpus: 1.5
    pids_limit: 200
    security_opt:
      - no-new-privileges:true
    cap_drop: [ALL]
    logging:
      driver: json-file
      options: { max-size: "10m", max-file: "3" }
    # Bridge network (it must reach the internal DB network); published on 127.0.0.1 only,
    # so the only way in from outside is Caddy.
    ports:
      - "127.0.0.1:8084:8080"
    environment:
      - TZ=Europe/Budapest
      - ASPNETCORE_URLS=http://+:8080
      - ConnectionStrings__DefaultConnection=Host=savepoint-db;Port=5432;Database=savepoint;Username=savepoint;Password=${SAVEPOINT_DB_PASSWORD}
      - IGDB__ClientId=${IGDB_CLIENT_ID}
      - IGDB__ClientSecret=${IGDB_CLIENT_SECRET}
      - Admin__UserName=${SAVEPOINT_ADMIN_USERNAME}
      - Admin__Email=${SAVEPOINT_ADMIN_EMAIL}
      - Admin__Password=${SAVEPOINT_ADMIN_PASSWORD}
      # Caddy's requests arrive from this bridge network's gateway: trust X-Forwarded-* from it only.
      - App__TrustedProxies=172.30.84.1
      # Host names the app answers to (the container health check uses 127.0.0.1).
      - AllowedHosts=savepoint.homemig.duckdns.org;localhost;127.0.0.1
    volumes:
      - ./savepoint-data:/data
    networks:
      - savepoint
      - savepoint-db
```

And under the top-level `networks:` key:

```yaml
  # SavePoint: outgoing internet for the IGDB import. Fixed subnet so the gateway IP is known.
  savepoint:
    ipam:
      config:
        - subnet: 172.30.84.0/24
          gateway: 172.30.84.1
  # SavePoint database: no internet access.
  savepoint-db:
    internal: true
```

Before adding, check the subnet isn't used by another network (**Debian (bash):** `docker network inspect $(docker network ls -q) --format '{{.Name}} {{range .IPAM.Config}}{{.Subnet}}{{end}}'`). If it is, pick another `/24` and change `App__TrustedProxies` to its gateway.

### 3. `caddy/Caddyfile`

**Check first: Caddy must see visitors' real IPs.** The admin rule below lets in private addresses only. That is safe only if Caddy runs with `network_mode: host` (which `reverse_proxy 127.0.0.1:8084` already implies). If Caddy ran on a Docker bridge network with published ports, every visitor would arrive from the bridge gateway (a private address) and the admin pages would be open to everyone. **Debian (bash):** `docker inspect caddy --format '{{.HostConfig.NetworkMode}}'` must print `host`.

Site block (replaces the old one):

```
# SavePoint: public game tracker with its own accounts.
savepoint.homemig.duckdns.org {
    # API bodies are tiny; refuse large uploads.
    request_body {
        max_size 1MB
    }

    header {
        Strict-Transport-Security "max-age=31536000"
        X-Content-Type-Options "nosniff"
        X-Frame-Options "DENY"
        Referrer-Policy "strict-origin-when-cross-origin"
        Permissions-Policy "camera=(), microphone=(), geolocation=(), payment=()"
        # Report-only for now: violations show in the browser console, nothing is blocked.
        # The sha256 is the theme script in index.html; update it if that script changes.
        Content-Security-Policy-Report-Only "default-src 'self'; script-src 'self' 'sha256-1y+B+SDMdQ742MUzUaRudpT4T7DrvLz1bDll9mv6vbI='; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://images.igdb.com https://*.playstation.net https://*.playstation.com https://*.steamstatic.com https://steamcdn-a.akamaihd.net; font-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'"
        -Server
    }

    # The container health check calls /healthz from inside; the internet doesn't need it.
    @healthz path /healthz
    handle @healthz {
        respond 404
    }

    # Admin area, admin API and job dashboard: home network and VPN only
    # (private ranges, plus 100.64.0.0/10 for Tailscale). The app still requires the Admin role.
    # The /api/auth/* admin paths are old endpoints, to be deleted in the app (security plan, Phase 1).
    @adminFromOutside {
        path /admin /admin/* /api/admin/* /hangfire /hangfire/* /api/auth/assign-role /api/auth/remove-role /api/auth/make-admin/* /api/auth/remove-admin/* /api/auth/users /api/auth/roles
        not remote_ip private_ranges 100.64.0.0/10
    }
    handle @adminFromOutside {
        respond "Not available from outside the home network." 403
    }

    handle {
        reverse_proxy 127.0.0.1:8084
    }
}
```

Global options (top of the Caddyfile; merge into an existing `servers` block if there is one). Against slow-header attacks that hold connections open. Body and write timeouts are left alone on purpose: they would break large Nextcloud uploads and Jellyfin streams on the same Caddy.

```
{
    servers {
        timeouts {
            read_header 10s
            idle 2m
        }
    }
}
```

Admin access is LAN/VPN-only (decision 2026-12-04). On the server, `/hangfire` from the home network additionally goes through Authelia (stricter than required); in the site block, after the `@adminFromOutside` handle:

```
    @hangfire path /hangfire /hangfire/*
    handle @hangfire {
        import authelia
        reverse_proxy 127.0.0.1:8084
    }
```

(The live Caddyfile is the source of truth for the exact form.)

### 4. Start and check

**Debian (bash):**
```bash
cd ~/homeserver
docker compose up -d savepoint-db savepoint
docker compose exec caddy caddy validate --config /etc/caddy/Caddyfile
docker compose restart caddy
docker compose ps savepoint savepoint-db
curl -fsS http://127.0.0.1:8084/healthz        # prints "Healthy"
ss -tln | grep 8084                            # must show 127.0.0.1:8084
docker logs --tail 50 savepoint
docker logs --tail 20 savepoint-db             # no permission errors after cap_drop
```

Then in a browser **from mobile data (not Wi-Fi)**:
- `https://savepoint.homemig.duckdns.org` shows SavePoint, sign-up works.
- `/hangfire`, `/admin` and `/api/admin/overview` show "Not available from outside the home network." (403).
- `/healthz` gives 404.
- The browser console shows no `Content-Security-Policy` report lines while clicking through the site. After a week without reports, rename the header to `Content-Security-Policy` to enforce it.

And from home Wi-Fi or the VPN: `/admin` works after signing in as admin; `/hangfire` first asks for the Authelia login.

Response headers check (**Debian (bash):**): `curl -sI https://savepoint.homemig.duckdns.org | grep -iE 'strict|content-security|x-frame|server'` (no `Server` line expected).

### 5. First import

The database starts empty. From the home network or VPN, sign in as the admin, open `https://savepoint.homemig.duckdns.org/hangfire` → *Recurring jobs*, and trigger in this order (each once):

1. `manual-full-base-data-sync`: genres, platforms, companies.
2. `biannual-full-sync`: every game that passes the import filter (`IgdbGameFilter`: full games only, with a cover and at least 1 IGDB rating, or 1 hype if unreleased; about 43,000 games in 2026-12). The job log starts with how many games match. Only one game import runs at a time; a second one is skipped.
3. `manual-rating-backfill`: only needed if games were imported before ratings existed.
4. `manual-adult-flag-backfill`: only needed if games were imported before the adult flag existed (it is queued once automatically anyway).

After that, weekly jobs keep the data current.

After upgrading from the 10-rating filter, trigger `biannual-full-sync` once. It adds only the missing games (about 31,000, roughly 10 minutes).

Games outside the filter are still reachable: when a search finds fewer than 5 games, the site also shows IGDB matches, and picking one imports it (`/api/game/igdb-search`, `/api/game/igdb/{id}/import`, anonymous, rate-limited; at most 500 such imports a day).

### 5a. PlayStation library

The PlayStation import reads users' public trophy and play data through one PSN account that SavePoint signs in with, using its NPSSO cookie.

1. In a browser, sign in at playstation.com with that account.
2. In the same browser, open `https://ca.account.sony.com/api/v1/ssocookie` and copy the value of `npsso` (64 characters).
3. Put it into `~/homeserver/.env` as `PSN_NPSSO=...` (`chmod 600`). The compose file maps it to `Psn__Npsso`. Recreate the container: `docker compose up -d savepoint`.

The NPSSO is as good as a password for that PlayStation account: never commit it, paste it into chats or tickets, or put it in a file other than `.env`. It expires after about 2 months. When the server log says `PSN token expired or invalid; renew PSN_NPSSO`, repeat steps 1-3. Leave `PSN_NPSSO` empty to switch the import off (the page then says it isn't set up on this server).

Cover and trophy images come from PlayStation's CDN, so the Caddy CSP `img-src` needs `https://*.playstation.net https://*.playstation.com` (included in the line in section 3). Steam library covers need `https://*.steamstatic.com https://steamcdn-a.akamaihd.net` in the same list.

### 6. Backups

- `~/homeserver/savepoint-data/` (sign-in keys; losing them only signs everyone out).
- The database, as a dump (safer than copying the live folder):

The update script takes a dump into `~/backups/savepoint` before every deploy. By hand, **Debian (bash):**
```bash
docker exec savepoint-db pg_dump -U savepoint -d savepoint -Fc > ~/backups/savepoint/savepoint-$(date +%F).dump
```

Restore: `docker exec -i savepoint-db pg_restore -U savepoint -d savepoint --clean < file.dump`.

### 7. Updating

Releases are automatic once a version is tagged:

1. In the SavePoint repo: `git tag v1.0.1` on the commit to release, then `git push origin v1.0.1`. (`v1.0.0` already exists on `57d13c8`; pushing an existing tag starts nothing.)
2. The release workflow tests, builds and scans the image, then pushes `ghcr.io/patriktpr271/savepoint` as `1.0.1`, `sha-<short sha>` and `stable`.
3. On the server, `scripts/savepoint-update.sh` (cron, every 5 minutes) sees the new `stable` image and:
   - takes a `pg_dump` into `~/backups/savepoint` (no backup, no update);
   - retags the current image as `homeserver-savepoint:previous` and the new one as `:local`;
   - runs `docker compose up -d savepoint` and waits up to 240 s for Docker health `healthy`;
   - on failure: switches back to `:previous`, records the image as bad (never retried) and sends a phone alert.
   Each deploy's backup, version and outcome go to `~/homeserver/savepoint-deploy/update.txt`.

Rules this puts on the app:
- The image must keep its `HEALTHCHECK` (an image without one counts as failed).
- Migrations run on start, and a rollback restores only the app, not the database: **migrations must stay backward compatible** (additive: new tables/columns/indexes, no drops or renames in the same release).
- A deploy restarts the container, which stops a running import (the next run skips games already imported).

Status 2026-12-04: the release workflow exists (`.github/workflows/release.yml`) but nothing has been released yet, so the script still logs "pull failed". After the first release, set the package to public once: GitHub → your profile → Packages → `savepoint` → Package settings → Change visibility → Public. Until then the server can't pull it without logging in.

## Running it locally the same way

**Windows (PowerShell):**
```powershell
Copy-Item .env.example .env   # then fill in the values
docker compose up -d --build
```

Open http://localhost:8084. For frontend development with hot reload, run the backend with `dotnet run` (it uses `appsettings.Development.json`, which expects PostgreSQL on `localhost:5432`) and `npm run dev` in `SavePointFrontend`.
