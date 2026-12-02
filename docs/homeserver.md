# Running SavePoint on the home server

SavePoint is a public game tracker: anyone can browse, sign up, save games to *Want to play* / *Finished*, make lists and write reviews. On the home server it runs as **one app container** (ASP.NET Core API + the built React frontend) and **one PostgreSQL container** on an internal network.

This file is the hand-back for the homeserver session (briefing section 8), followed by the exact blocks to add on the server.

## Hand-back summary

| # | Item | Value |
|---|------|-------|
| 1 | Repository / branch | `git@github.com:patriktpr271/SavePoint.git`, branch `feature/homeserver` (build context: repo root, `Dockerfile`) |
| 2 | Login option | **C: the app's own accounts.** Public sign-up, no Authelia in front of the site. Optional: Authelia (role `admin`) in front of `/hangfire` only, see below. |
| 3 | Proposed subdomain | `savepoint.homemig.duckdns.org` (chosen by Patrik) |
| 4 | Port / listen variable | Container listens on `8080` (`ASPNETCORE_URLS=http://+:8080`), published as **`127.0.0.1:8084`**. Bridge network, not host network (it must join the database's internal network). Check 8084 is free: `ss -tln \| grep 8084`. |
| 5 | Environment variables | See [Environment variables](#environment-variables). Secrets: `SAVEPOINT_DB_PASSWORD`, `IGDB_CLIENT_ID`, `IGDB_ACCESS_TOKEN`, `SAVEPOINT_ADMIN_PASSWORD`. |
| 6 | Data folders | `savepoint-data/` (app, `/data`): only the sign-in encryption keys, a few KB. `savepoint-db/` (PostgreSQL): all app data, roughly 100–300 MB after a full IGDB import (~25k games). Back up both; the database with `pg_dump` (see below). |
| 7 | Extra container | `postgres:17.2-alpine`, `mem_limit: 256m` (about 50 MB idle). App `mem_limit: 640m` (about 100 MB idle, more during imports). |
| 8 | Health endpoint | `GET /healthz` (no login; checks the database). Image health check: `dotnet SavePoint.Host.dll healthcheck` (built in; the image has no shell). |
| 9 | Outgoing traffic | App → `api.igdb.com` and `id.twitch.tv` (HTTPS) for the game import. Visitors' browsers load cover images from `images.igdb.com` directly. No access to other services on the server. The database has no internet access. |

What the app already does for the briefing's requirements: non-root, works with `read_only: true` (writes only to `/tmp` and `/data`), configuration only from environment variables, trusts `X-Forwarded-*` only from configured proxies (`App__TrustedProxies`), logs to stdout without secrets, served at the root of its own subdomain.

Security for public sign-up (option C): passwords of 8+ characters with upper case, lower case and a digit; lockout after 5 failed sign-ins (5 minutes); sign-in and sign-up limited to 10 requests per minute per IP (HTTP 429); sign-in cookie is HttpOnly and Secure over HTTPS; the Hangfire dashboard needs the in-app `Admin` role; no admin account exists unless `SAVEPOINT_ADMIN_PASSWORD` is set.

## Environment variables

Names for `~/homeserver/.env.example` (values go only into `~/homeserver/.env`, `chmod 600`):

| Variable | Meaning | Example (fake) | Secret |
|---|---|---|---|
| `SAVEPOINT_DB_PASSWORD` | Password of the `savepoint` PostgreSQL user | `Xk3…long random…` | yes |
| `IGDB_CLIENT_ID` | Twitch developer app client ID, for the IGDB import | `abc123clientid` | yes |
| `IGDB_ACCESS_TOKEN` | IGDB/Twitch credential used by the import (config key `IGDB:AccessToken`) | `xyz789token` | yes |
| `SAVEPOINT_ADMIN_USERNAME` | In-app admin username, created on first start | `admin` | no |
| `SAVEPOINT_ADMIN_EMAIL` | In-app admin email | `admin@example.com` | no |
| `SAVEPOINT_ADMIN_PASSWORD` | In-app admin password; leave empty for no admin | (8+ chars, upper, lower, digit) | yes |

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

```
# SavePoint: public game tracker with its own accounts (option C).
savepoint.homemig.duckdns.org {
    header Strict-Transport-Security "max-age=31536000"
    reverse_proxy 127.0.0.1:8084
}
```

Optional, recommended: put Authelia in front of the job dashboard only (the app already requires its own `Admin` role there):

```
savepoint.homemig.duckdns.org {
    header Strict-Transport-Security "max-age=31536000"
    @hangfire path /hangfire /hangfire/*
    route @hangfire {
        import authelia
        reverse_proxy 127.0.0.1:8084
    }
    reverse_proxy 127.0.0.1:8084
}
```

with this rule in `authelia/config/configuration.yml`:

```yaml
    - domain: 'savepoint.homemig.duckdns.org'
      resources:
        - '^/hangfire([/?].*)?$'
      policy: 'two_factor'
      subject:
        - 'group:admin'
```

Without the optional block, no Authelia change is needed.

### 4. Start and check

**Debian (bash):**
```bash
cd ~/homeserver
docker compose build savepoint
docker compose up -d savepoint-db savepoint
docker compose restart caddy
docker compose ps savepoint savepoint-db
curl -fsS http://127.0.0.1:8084/healthz        # prints "Healthy"
ss -tln | grep 8084                            # must show 127.0.0.1:8084
docker logs --tail 50 savepoint
```

Then in a browser, also from mobile data: `https://savepoint.homemig.duckdns.org` shows SavePoint (no Authelia page), sign-up works, and `/hangfire` asks for a login.

### 5. First import

The database starts empty. Sign in as the admin, open `https://savepoint.homemig.duckdns.org/hangfire` → *Recurring jobs*, and trigger in this order (each once):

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
