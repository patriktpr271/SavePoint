# Running SavePoint on the home server

SavePoint is a public game tracker: anyone can browse, sign up, save games to *Want to play* / *Finished*, make lists and write reviews. On the home server it runs as **one app container** (ASP.NET Core API + the built React frontend) and **one PostgreSQL container** on an internal network.

This file is the hand-back for the homeserver session (briefing section 8), followed by the exact blocks to add on the server.

## Hand-back summary

| # | Item | Value |
|---|------|-------|
| 1 | Repository / branch | `git@github.com:patriktpr271/SavePoint.git`, branch `feature/homeserver` (build context: repo root, `Dockerfile`) |
| 2 | Login option | **C: the app's own accounts.** Public sign-up, no Authelia in front of the site. Admin area (`/admin`, `/api/admin/*`) and `/hangfire` are reachable only from the home network or VPN (Caddy rule, see below). |
| 3 | Proposed subdomain | `savepoint.homemig.duckdns.org` (chosen by Patrik) |
| 4 | Port / listen variable | Container listens on `8080` (`ASPNETCORE_URLS=http://+:8080`), published as **`127.0.0.1:8084`**. Bridge network, not host network (it must join the database's internal network). Check 8084 is free: `ss -tln \| grep 8084`. |
| 5 | Environment variables | See [Environment variables](#environment-variables). Secrets: `SAVEPOINT_DB_PASSWORD`, `IGDB_CLIENT_ID`, `IGDB_ACCESS_TOKEN`, `SAVEPOINT_ADMIN_PASSWORD`. |
| 6 | Data folders | `savepoint-data/` (app, `/data`): only the sign-in encryption keys, a few KB. `savepoint-db/` (PostgreSQL): all app data, roughly 100–300 MB after a full IGDB import (~25k games). Back up both; the database with `pg_dump` (see below). |
| 7 | Extra container | `postgres:17.2-alpine`, `mem_limit: 256m` (about 50 MB idle). App `mem_limit: 640m` (about 100 MB idle, more during imports). |
| 8 | Health endpoint | `GET /healthz` (no login; checks the database). Image health check: `dotnet SavePoint.Host.dll healthcheck` (built in; the image has no shell). |
| 9 | Outgoing traffic | App → `api.igdb.com` and `id.twitch.tv` (HTTPS) for the game import. Visitors' browsers load cover images from `images.igdb.com` directly. No access to other services on the server. The database has no internet access. |

What the app already does for the briefing's requirements: non-root, works with `read_only: true` (writes only to `/tmp` and `/data`), configuration only from environment variables, trusts `X-Forwarded-*` only from configured proxies (`App__TrustedProxies`), logs to stdout without secrets, served at the root of its own subdomain.

Security for public sign-up (option C): passwords of 8+ characters with upper case, lower case and a digit; (account lockout after failed sign-ins is configured but not yet switched on in the login call: security plan, Phase 1); sign-in and sign-up limited to 10 requests per minute per IP (HTTP 429); sign-in cookie is HttpOnly and Secure over HTTPS; the admin area and Hangfire dashboard need the in-app `Admin` role and are blocked by Caddy outside the home network/VPN; no admin account exists unless `SAVEPOINT_ADMIN_PASSWORD` is set.

## Environment variables

Names for `~/homeserver/.env.example` (values go only into `~/homeserver/.env`, `chmod 600`):

| Variable | Meaning | Example (fake) | Secret |
|---|---|---|---|
| `SAVEPOINT_DB_PASSWORD` | Password of the `savepoint` PostgreSQL user | `Xk3…long random…` | yes |
| `IGDB_CLIENT_ID` | Twitch developer app client ID, for the IGDB import | `abc123clientid` | yes |
| `IGDB_ACCESS_TOKEN` | IGDB/Twitch credential used by the import (config key `IGDB:AccessToken`) | `xyz789token` | yes |
| `SAVEPOINT_ADMIN_USERNAME` | In-app admin username, created on first start | `admin` | no |
| `SAVEPOINT_ADMIN_EMAIL` | In-app admin email | `admin@example.com` | no |
| `SAVEPOINT_ADMIN_PASSWORD` | In-app admin password; leave empty for no admin. **Remove it from `.env` and recreate the container once the admin exists**, so it doesn't stay readable via `docker inspect`. | (8+ chars, upper, lower, digit) | yes |

Set by the compose file (not secrets): `ASPNETCORE_URLS`, `ConnectionStrings__DefaultConnection` (built from the DB password), `App__TrustedProxies`, `TZ`. Optional: `RateLimit__AuthPerMinute` (default 10), `Hangfire__WorkerCount` (default 2).

> The IGDB credentials and an Azure SQL password were committed to this public repo in the past. They were removed from the files, but they are still in git history: **rotate them** (new Twitch client secret / token) before use.

## Server changes

### 1. Code

**Debian (bash):**
```bash
git clone -b feature/homeserver https://github.com/patriktpr271/SavePoint.git ~/apps/savepoint
mkdir -p ~/homeserver/savepoint-data ~/homeserver/savepoint-db
```

### 2. `docker-compose.yml` (homeserver repo)

```yaml
  # SavePoint (public game tracker). Source: ~/apps/savepoint. See docs/savepoint.md.
  savepoint-db:
    container_name: savepoint-db
    image: postgres:17.2-alpine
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
    build: ../apps/savepoint
    image: homeserver-savepoint:local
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
      - IGDB__AccessToken=${IGDB_ACCESS_TOKEN}
      - Admin__UserName=${SAVEPOINT_ADMIN_USERNAME}
      - Admin__Email=${SAVEPOINT_ADMIN_EMAIL}
      - Admin__Password=${SAVEPOINT_ADMIN_PASSWORD}
      # Caddy's requests arrive from this bridge network's gateway: trust X-Forwarded-* from it only.
      - App__TrustedProxies=172.30.84.1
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
        Content-Security-Policy-Report-Only "default-src 'self'; script-src 'self' 'sha256-1y+B+SDMdQ742MUzUaRudpT4T7DrvLz1bDll9mv6vbI='; style-src 'self' 'unsafe-inline'; img-src 'self' data: https://images.igdb.com; font-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'"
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

No Authelia change is needed: admin access is LAN/VPN-only instead (decision 2026-12-04).

### 4. Start and check

**Debian (bash):**
```bash
cd ~/homeserver
docker compose build savepoint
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

And from home Wi-Fi or the VPN: `/hangfire` and `/admin` work after signing in as admin.

Response headers check (**Debian (bash):**): `curl -sI https://savepoint.homemig.duckdns.org | grep -iE 'strict|content-security|x-frame|server'` (no `Server` line expected).

### 5. First import

The database starts empty. From the home network or VPN, sign in as the admin, open `https://savepoint.homemig.duckdns.org/hangfire` → *Recurring jobs*, and trigger in this order (each once):

1. `manual-full-base-data-sync`: genres, platforms, companies.
2. `biannual-full-sync`: all games (a few hours for ~25k games; IGDB rate limits apply).
3. `manual-rating-backfill`: only needed if games were imported before ratings existed.

After that, weekly jobs keep the data current.

### 6. Backups

- `~/homeserver/savepoint-data/` (sign-in keys; losing them only signs everyone out).
- The database, as a dump (safer than copying the live folder):

**Debian (bash):**
```bash
docker exec savepoint-db pg_dump -U savepoint -d savepoint -Fc > ~/backups/savepoint-$(date +%F).dump
```

Restore: `docker exec -i savepoint-db pg_restore -U savepoint -d savepoint --clean < file.dump`.

### 7. Updating

**Debian (bash):**
```bash
cd ~/apps/savepoint && git pull
cd ~/homeserver && docker compose build savepoint && docker compose up -d savepoint
```

Database migrations run automatically on start.

## Running it locally the same way

**Windows (PowerShell):**
```powershell
Copy-Item .env.example .env   # then fill in the values
docker compose up -d --build
```

Open http://localhost:8084. For frontend development with hot reload, run the backend with `dotnet run` (it uses `appsettings.Development.json`, which expects PostgreSQL on `localhost:5432`) and `npm run dev` in `SavePointFrontend`.
