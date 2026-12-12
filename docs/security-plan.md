# SavePoint: security review and hardening plan

Status: **plan only, nothing implemented yet.** Reviewed 2026-12-03 on branch `feature/homeserver` (commit `84ed14b`).

Deployment being protected: one app container (ASP.NET Core 8 API + built React frontend) and PostgreSQL 17 on the home server, reachable at `savepoint.homemig.duckdns.org` through Caddy on the home's public IP, with public sign-up.

---

## 1. What the app does today

| Area | Features | Who can use it |
|---|---|---|
| Browsing | Game catalogue (~25k games from IGDB): search, filters (platform, company, genre, year, rating), sorting, paging, popular games, game details | Anyone |
| Accounts | Sign up, sign in (email or username), sign out, "me" endpoint. Cookie sign-in (ASP.NET Identity), 7-day sliding expiry | Anyone / signed-in |
| Tracking | Default lists *Want to play* and *Finished*, move a game to Finished | Signed-in |
| Lists | Create, edit, delete custom lists (public/private), add/remove games, browse public lists, up/down votes | Read: anyone (public lists). Write: owner |
| Reviews | 1–5 rating + text (10–2000 chars), edit/delete own, per-game average and count, per-user statistics. Optional AWS sentiment analysis (switched off on the home server) | Read: anyone. Write: owner |
| Profile | Own profile page with lists and reviews | Signed-in |
| Admin area | Overview (counts, recent imports), user list with search, make/remove admin, suspend/restore, delete user | `Admin` role |
| Background jobs | Hangfire: IGDB imports (base data, full sync, rating backfill), weekly refresh, popularity. Dashboard at `/hangfire` | `Admin` role |
| Ops | `/healthz` (DB check), built-in container health check, migrations on start, admin seeded from env | — |

## 2. Security already in place (good)

- **Container**: chiseled .NET image (no shell, no package manager), non-root (`1000:1000`), `read_only: true` root filesystem, memory limits on both containers.
- **Network**: app published on `127.0.0.1:8084` only, so Caddy is the only way in. PostgreSQL is on an `internal: true` network with no internet and no published port.
- **Reverse proxy**: `X-Forwarded-*` is trusted only from the configured proxy IP (`App__TrustedProxies`), so clients can't spoof their IP.
- **Secrets**: from environment / `.env` only; `.env` is git-ignored and docker-ignored. No admin account unless `SAVEPOINT_ADMIN_PASSWORD` is set.
- **Auth**: Identity password hashing, password rules (8+, upper, lower, digit), HttpOnly cookie, `SameSite=Lax`, cookie keys persisted in `/data/keys`, security stamp re-checked every minute (suspension and role removal apply within ~1 min).
- **Rate limit**: 10 requests/min per IP on sign-in and sign-up.
- **Authorization**: owner checks on list/review edits and deletes; private lists hidden in list endpoints; admin endpoints and Hangfire dashboard require the `Admin` role; admin can't demote, suspend or delete themself.
- **Errors**: stack traces and internal messages only in Development. Swagger only in Development.
- **Data access**: EF Core LINQ only (no raw SQL), so no SQL injection found. React escapes output; no `dangerouslySetInnerHTML`.
- **Input validation**: lengths on review text, list name/description, register fields; `pageSize` capped at 100; sort fields allow-listed.

## 3. Findings

Ordered by priority. **H** = fix before/at go-live, **M** = soon after, **L** = nice to have.

### Platform and dependencies

| # | Pri | Finding | Where |
|---|---|---|---|
| F1 | H | **.NET 8 is out of support since 10 Nov 2026.** No more security patches for the runtime or the `aspnet:8.0` image. | `Dockerfile`, all `.csproj` |
| F2 | H | **Leaked secrets are still in public git history** (IGDB/Twitch credentials, an old Azure SQL password: e.g. commits `b67d717`, `316d839`). Already noted in `docs/homeserver.md`; must be rotated before the import is used. | git history |
| F3 | M | Vulnerable NuGet packages: `AutoMapper 12.0.1` (3 high advisories), `Newtonsoft.Json 11.0.1` transitive (high, DoS on deeply nested JSON). Practical risk is low here (they only handle internal data), but they show up in every scan. | `dotnet list package --vulnerable` |
| F4 | M | npm: `react-router-dom` (ships in the bundle) has high advisories (open-redirect/XSS). The rest (`vite`, `rollup`, `tar`, `postcss`…) are build-time only and don't reach the server, but should be updated. | `npm audit --omit=dev` |
| F5 | L | `postgres:17.2-alpine` is an old minor release; later 17.x releases contain security fixes. | `docker-compose.yml` |

### Authentication and accounts

| # | Pri | Finding | Where |
|---|---|---|---|
| F6 | H | **Account lockout never happens.** Login calls `PasswordSignInAsync(..., lockoutOnFailure: false)`, so the "lockout after 5 failed sign-ins" in `docs/homeserver.md` is not true. Only the per-IP rate limit slows guessing; a botnet with many IPs can guess one account's password without limit. | `AuthController.cs:87` |
| F7 | H | **Legacy admin endpoints bypass the new admin rules.** `api/auth/assign-role`, `remove-role`, `make-admin`, `remove-admin`, `users`, `roles` still exist next to `AdminController`. They don't refresh the security stamp, let an admin remove their own/the last admin role, accept any role name, and `users` loads every user unpaged. | `AuthController.cs:157-276` |
| F8 | M | Duplicate sign-up endpoint `POST /api/User/register` skips adding the `User` role. Remove it. | `UserController.cs` |
| F9 | M | **Sign-up spam**: no CAPTCHA, no email confirmation. 10/min per IP is still ~14,000 accounts/day from one IP, unlimited from many. | `AuthController.cs`, `IdentityConfiguration.cs` |
| F10 | M | Admin accounts have password-only sign-in (no 2FA), and the admin password stays in the container's environment (`docker inspect`) after the first start. | `IdentityConfiguration.cs`, `DatabaseSeederService.cs` |
| F11 | L | Cookie: `SecurePolicy = SameAsRequest` (works behind Caddy, but `Always` is safer); default cookie name instead of a `__Host-` prefixed one. | `IdentityConfiguration.cs:50` |
| F12 | L | **CSRF depends on `SameSite=Lax` only.** Every other site on `*.homemig.duckdns.org` (your other home server services) counts as *same-site*, so an XSS in any of them could send requests to SavePoint with the user's cookie. An antiforgery header on state-changing requests closes this. | `IdentityConfiguration.cs` |
| F13 | L | Login timing reveals whether a username/email exists (unknown user returns before any password hash). Sign-up already reveals it through "already taken" errors, so low value. | `AuthController.cs:82` |

### Authorization and data exposure

| # | Pri | Finding | Where |
|---|---|---|---|
| F14 | M | **Private list contents leak**: `GET /api/List/{id}/games/{gameId}/check` needs no sign-in and doesn't check whether the list is private, so anyone who knows a list id can test which games are in it. | `ListController.cs:142`, `UserListService.cs:207` |
| F15 | L | CORS allows `localhost` and `savepoint.local` origins **with credentials** in Production. The site is same-origin in production, so CORS isn't needed there at all. | `CorsConfiguration.cs` |
| F16 | L | `AllowedHosts: "*"`: the app answers to any `Host` header. | `appsettings.json` |
| F17 | L | `ArgumentException` messages are returned to the client as-is in Production. | `GlobalExceptionMiddleware.cs` |

### Availability (DDoS and abuse)

| # | Pri | Finding | Where |
|---|---|---|---|
| F18 | H | **The home IP is public and unprotected.** DuckDNS points straight at the home connection; all home services share that IP. A volumetric DDoS fills the upload/download line before any software on the server sees a packet. Nothing on the server can fix that; only an upstream network (CDN/tunnel/VPS) can. **Accepted risk** (decision 2026-12-04): handled with layers B–E and an incident playbook. | Architecture |
| F19 | H | **No general rate limit.** Only sign-in/sign-up are limited. Every other endpoint (search, reviews, lists, votes, `/healthz`) is unlimited per IP. | `HostingConfiguration.cs` |
| F20 | M | **Expensive search**: `name LIKE '%term%' OR summary LIKE '%term%'` on ~25k games with no index that helps, term length unlimited, filter arrays (`platforms`, `companies`, `genres`) unlimited. Cheap to send, costly to answer: the easiest app-level DoS. | `GameRepository.cs:40`, `GameController.cs` |
| F21 | M | No caching of public, rarely-changing data (lookups, popular games, game details): every request hits PostgreSQL. | controllers |
| F22 | M | Kestrel and DB defaults: 30 MB request bodies, unlimited connections, default connection pool (100) against a DB container capped at 256 MB, `EnableRetryOnFailure(10)` which multiplies load when the DB is already struggling. | `DatabaseConfiguration.cs`, Kestrel defaults |
| F23 | M | No per-user quotas: one account can create unlimited lists, list items, reviews and votes. | services |
| F24 | M | No CPU limits, PID limits or log size limits: a flood against SavePoint can starve the other home server containers (Jellyfin etc.) or fill the disk with logs. | `docker-compose.yml` |
| F25 | L | `/healthz` is public and runs a DB query on each call. | `WebApiConfiguration.cs:53` |

### Browser-side hardening

| # | Pri | Finding | Where |
|---|---|---|---|
| F26 | M | **No security headers** in the Docker deployment: no `Content-Security-Policy`, `X-Content-Type-Options`, `X-Frame-Options`/`frame-ancestors`, `Referrer-Policy`, `Permissions-Policy` (they only exist in the old IIS `web.config`). Caddy only adds HSTS. | Caddyfile, `web.config` |
| F27 | L | Inline theme script in `index.html` will need a CSP hash (or moving to a file) once a CSP is added. | `SavePointFrontend/index.html` |

---

## 4. DDoS: what is realistic on a home connection

Think of it as layers. Each layer stops a different kind of attack; the lower layers cannot replace the top one.

```
Internet ─► [A] Edge network (Cloudflare / VPS)    not used (DuckDNS decision); would stop volumetric floods
          ─► [B] Router + host firewall            only 443 open (or nothing, with a tunnel)
          ─► [C] Caddy + CrowdSec                   per-IP limits, timeouts, ban known bad IPs
          ─► [D] SavePoint app                      per-endpoint/per-user limits, caching, cheap queries
          ─► [E] Containers                         CPU/memory/PID limits so the rest of the server survives
```

### Layer A: edge — **decided: stay on DuckDNS, no CDN/tunnel** (2026-12-04)

Considered options, for the record:

| Option | Cost | Hides home IP | Stops volumetric DDoS |
|---|---|---|---|
| A1. Cloudflare Tunnel + own domain | ~€10/year | Yes | Yes |
| A2. Small VPS as front proxy over WireGuard | ~€4–5/month | Yes | Partly |
| **A3. Keep DuckDNS direct (chosen)** | Free | No | No |

What this choice means:
- **Accepted risk**: a large volumetric flood (UDP/SYN floods, booter services) fills the home line and takes *all* home services offline while it lasts. Nothing on the server can prevent that. Such attacks are rare against small hobby sites; the realistic threats are bots, scanners, credential stuffing, sign-up spam and application-level floods, and layers B–E handle those.
- **Layers B–E are now the whole defence**, so CrowdSec, Caddy rate limits and host connection limits move up to Phase 0/1 (see the plan).
- **Simpler IP handling**: Caddy sees visitors' real IPs directly, so per-IP limits work without extra trusted-proxy setup.
- **Reduce what the IP exposes**: everything that doesn't have to be public (Jellyfin, *arr apps, Hangfire, admin pages, SSH) should be LAN/VPN-only (WireGuard/Tailscale), so an attacker who finds the IP finds as little as possible.
- **Incident playbook** (for when a flood does happen): see Phase 3.
- **Upgrade path stays open**: if attacks happen in practice, A1 can be added later without app changes beyond Caddy's `trusted_proxies`/`CF-Connecting-IP` setting (otherwise all visitors would share Cloudflare's IPs and the per-IP limits would block everyone at once).

### Layer B: router and host

- Router: forward only 443 (and 80 for ACME/redirects) to the server, plus the VPN port if you use WireGuard. UPnP off. Every extra forwarded port is extra load on the router's connection table during a flood.
- Host connection limits in `nftables` (in front of Caddy): cap new connections per source IP (e.g. `limit rate over 30/second` per IP on 80/443) and concurrent connections per IP (`ct count over 50`). SYN cookies on (`net.ipv4.tcp_syncookies=1`, Debian default). This stops a single IP or small botnet from exhausting Caddy before rate limits even run.
- Host firewall (`ufw`/`nftables`): default deny inbound; allow 80/443 and SSH from LAN/VPN only. Docker's published ports bypass `ufw`, which is why `127.0.0.1:` publishing matters: keep it that way for every container.
- SSH: keys only, not exposed to the internet (use WireGuard/Tailscale for remote admin).
- `unattended-upgrades` for the OS; regular `docker compose pull`/rebuild for images.

### Layer C: Caddy

- **Rate limiting** with the `caddy-ratelimit` module (needs a custom Caddy build, e.g. `xcaddy` or a prebuilt image with the module). Suggested starting point, per client IP:
  - `/api/auth/*`: 10/min (same as the app, so Caddy rejects before the app works).
  - `/api/*`: ~300/min.
  - static files: higher or unlimited (cached by the browser anyway).
- **Timeouts and sizes** against slow-loris style attacks: `servers { timeouts { read_header 10s read_body 30s idle 2m } }`, `request_body { max_size 1MB }`.
- **CrowdSec** (Caddy log parser + firewall or Caddy bouncer): bans IPs that scan, brute-force or crawl aggressively, plus the community blocklist. Lighter alternative: `fail2ban` on Caddy's JSON access log (401/429 bursts).
- Block `/healthz` from outside (the container health check calls it from inside).
- `/hangfire` and `/api/admin/*`: allow only from LAN/VPN IPs, **or** put Authelia (two-factor) in front, as already drafted in `docs/homeserver.md`. Make this mandatory, not optional.
- Security headers (F26), e.g.:
  ```
  header {
      Strict-Transport-Security "max-age=31536000; includeSubDomains"
      X-Content-Type-Options "nosniff"
      X-Frame-Options "DENY"
      Referrer-Policy "strict-origin-when-cross-origin"
      Permissions-Policy "camera=(), microphone=(), geolocation=()"
      Content-Security-Policy "default-src 'self'; img-src 'self' https://images.igdb.com data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'sha256-<hash of the theme script>'; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'"
      -Server
  }
  ```
  (CSP to be checked against the real page before enforcing; start with `Content-Security-Policy-Report-Only`.)
- Optional: country filtering if the audience is only Hungary/EU (CrowdSec GeoIP scenario or a Caddy GeoIP module).

### Layer D: the app (fallback when something gets past C)

- **Global rate limiter** (ASP.NET Core `AddRateLimiter` already in place): per-IP token bucket for all endpoints; partition IPv6 clients by `/64` (one home has a whole `/64`).
- Stricter **write limits per user** (reviews, list create, add-to-list, votes), e.g. 30/min per user.
- **Concurrency limiter** on `GET /api/game` with a search term (e.g. max 10 in flight, short queue).
- **Cheaper search**: limit term length (e.g. 100 chars) and filter arrays (e.g. 20 ids each); add PostgreSQL `pg_trgm` GIN indexes on `Name` (and `Summary`, or drop summary search), or switch to full-text search.
- **Output caching** for anonymous GETs: lookups (hours), popular games (minutes), game details (minutes). Most traffic then never touches the database.
- **Kestrel limits**: `MaxRequestBodySize` ~1 MB (API bodies are tiny), `RequestHeadersTimeout`, `MaxConcurrentConnections` sized for the server.
- **Database**: `Maximum Pool Size=20` and `Command Timeout=15` in the connection string; fewer retries (`EnableRetryOnFailure(3)`).
- **Quotas**: e.g. max 100 lists per user, 1,000 games per list.
- **Sign-up abuse**: Cloudflare Turnstile on sign-up (and on sign-in after a few failures). Works without moving DNS to Cloudflare. Optionally email confirmation later (needs an SMTP sender; `NoOpEmailSender` today).

### Layer E: containers

Add to both services in `docker-compose.yml` (app values as a starting point):

```yaml
    cpus: 1.5                       # db: 1.0
    pids_limit: 200
    cap_drop: [ALL]                 # db needs a few back: CHOWN, SETUID, SETGID, FOWNER, DAC_OVERRIDE
    security_opt: [no-new-privileges:true]
    logging:
      driver: json-file
      options: { max-size: "10m", max-file: "3" }
```

---

## 5. Plan

Each phase is one reviewable change. Nothing here has been started.

### Phase 0: before opening to the public (small, mostly config)

Status 2026-12-04: the repo parts are written (`docker-compose.yml`, `docs/homeserver.md`). The rest has to be done by hand on the server, the router and the Twitch console.

| # | Step | Where | Status |
|---|---|---|---|
| 1 | **Rotate leaked secrets** (F2): in the Twitch developer console create a new client secret, generate a new app access token, put both in `~/homeserver/.env`, recreate the container. Confirm the old Azure SQL server/database is deleted in the Azure portal. Optional: purge history with `git filter-repo` (rotation is what matters). | Twitch console, Azure portal, server | manual |
| 2 | **Admin area, admin API and Hangfire LAN/VPN-only** (F10): Caddy `@adminFromOutside` rule. Check first that Caddy runs with `network_mode: host`. | `docs/homeserver.md` §3 → server Caddyfile | written, apply on server |
| 3 | **Security headers, 1 MB body limit, header/idle timeouts** (F26). CSP in report-only mode; enforce after a week without reports. | `docs/homeserver.md` §3 → server Caddyfile | written, apply on server |
| 4 | **Block `/healthz` from outside** (F25). | `docs/homeserver.md` §3 | written, apply on server |
| 5 | **Container limits**: CPU, PIDs, `cap_drop`, `no-new-privileges`, log rotation (F24). | `docker-compose.yml`, `docs/homeserver.md` §2 | written, apply on server |
| 6 | **Host and router check** (layer B), see the checklist below. | router, server | manual |
| 7 | **Remove `SAVEPOINT_ADMIN_PASSWORD` from `.env`** once the admin exists, then `docker compose up -d savepoint` (F10). | server | manual |

Host and router checklist (**Debian (bash)** on the server):

```bash
sudo ss -tlnp | grep -v '127.0.0.1\|::1'     # everything listed is reachable from the LAN; is each one meant to be?
sudo ufw status verbose                       # expect: default deny (incoming)
grep -E '^(PasswordAuthentication|PermitRootLogin)' /etc/ssh/sshd_config   # expect: no / no (or prohibit-password)
systemctl is-enabled unattended-upgrades      # expect: enabled
```

On the router: port forwards only 80 and 443 to the server (plus the WireGuard UDP port if you use WireGuard; none for Tailscale), **no** forward for SSH or any other service, UPnP off, router admin page not reachable from the internet. From mobile data, `nmap -Pn --top-ports 100 homemig.duckdns.org` (or an online port scanner) should show only 80/443 open.

### Phase 1: app fixes (done 2026-12-04, on `feature/homeserver`, not yet released)

1. Login locks the account for 5 minutes after 5 wrong passwords; suspended accounts get their own message (F6).
2. Legacy admin endpoints in `AuthController` and `UserController.register` deleted; the frontend already used `AdminController` only (F7, F8).
3. `GET /api/List/{id}/games/{gameId}/check` respects private lists (F14).
4. CORS: no extra origins in production (`Cors:AllowedOrigins` if ever needed; Vite origins in development only) (F15). `AllowedHosts` set by compose (F16). Generic message for `ArgumentException` outside development (F17).
5. Cookie: `__Host-SavePoint`, always Secure outside development/tests (F11). **Deploying this signs everyone out once** (new cookie name). CSRF: instead of an antiforgery token, the server refuses POST/PUT/PATCH/DELETE under `/api` whose `Origin` isn't the app's own, or whose `Sec-Fetch-Site` is `same-site`/`cross-site` (no frontend change needed) (F12).
6. Rate limits: per client (IPv4 or IPv6 /64) token bucket 300/min with bursts of 100; 30 writes/min per signed-in account; sign-in/sign-up 10/min; `/healthz` exempt (F19, F23).
7. Search: term ≤ 100 chars, ≤ 20 values per filter, page ≤ 1000, wildcards escaped; at most 8 text searches at once (queue 16); `pg_trgm` GIN indexes on `lower(Name)` and `lower(Summary)` (migration `AddGameSearchTrigramIndexes`, additive) (F20).
8. Output cache (32 MB) for anonymous GETs: lookups 1 h, games 1 min (F21).
9. Kestrel: 1 MB bodies, 15 s header timeout, 500 connections. Npgsql: pool 30, 15 s connect timeout, 60 s command timeout, 3 retries instead of 10. Quotas: 100 lists per user, 2,000 games per list (F22, F23).
10. Also: `IGDB:ClientSecret` (old `IGDB:AccessToken` still read); CI's two 429 test failures fixed (test host has its own high limits).

### Phase 2: platform upgrade (done 2026-12-04, on `feature/homeserver`, not yet released)

1. **.NET 8 → .NET 10 (LTS)** (F1): all projects on `net10.0` with EF Core / ASP.NET 10.0.x packages; Docker images `sdk:10.0` and `aspnet:10.0-noble-chiseled`. The backend now builds with warnings as errors (nullable fixes, `KnownIPNetworks` instead of the obsolete `KnownNetworks`, Hangfire's `RecurringJobOptions` overload). A malformed CIDR in `App__TrustedProxies` now stops startup instead of being ignored.
2. AutoMapper removed (F3): hand-written mappings in `SavePoint.BusinessLogic/Mappings/DtoMappings.cs`, with tests. `Newtonsoft.Json` pinned to 13.0.4 (IGDB pulled in 11.0.1). FluentAssertions stays on 7.x (8 is commercial). Unused packages dropped (Testcontainers, fake JWT auth, EF InMemory).
3. Frontend dependencies updated (F4): `npm audit` reports 0 vulnerabilities; lint is clean and now blocks CI. PostgreSQL is on 17.11 (F5, done in Phase 1).
4. CI (`.github/workflows/ci.yml`) fails on vulnerable NuGet packages, `npm audit --audit-level=high`, lint errors, test failures and HIGH/CRITICAL fixable findings in a Trivy scan of the image. `release.yml` publishes to GHCR from `v*` tags (CI → build → Trivy → push). Dependabot updates NuGet, npm, Docker and actions weekly; all actions are pinned to commit SHAs. The old Azure deploy workflow was removed.

### Phase 3: protection without a CDN (DuckDNS decision) (done 2026-12-05, on the home server)

Done in the homeserver repo (`~/homeserver`, commit `8f0326a`); details live in its docs, listed below.

1. **CrowdSec** (`docs/crowdsec.md`): `crowdsecurity/crowdsec:v1.8.2` container reading Caddy's JSON access log (collections `caddy`, `http-cve`, `base-http-scenarios`) plus the community blocklist. Bans are enforced in the kernel by `crowdsec-firewall-bouncer` (nftables), 4 h by default. Whitelisted: `192.168.0.0/16`, `100.64.0.0/10`, localhost.
2. **Caddy rate limits** (`docs/crowdsec.md#caddy-rate-limit`): custom image `homeserver-caddy:2.11.9-ratelimit` with `caddy-ratelimit`. SavePoint only, per client IP: `/api/auth/*` 10/min, `/api/*` 300/min, 429 with `Retry-After`. Rollback to stock `caddy:2.11.9` is documented.
3. **nftables** (`docs/firewall.md`, `scripts/firewall/`): own table `inet homeserver` (Docker's rules untouched). From outside only TCP 80/443, UDP 443 and UDP 41641 (Tailscale); per-IP caps on 80/443 of 30 new connections/s (burst 60) and 50 open; new outside connections to Docker-published ports blocked; IPv6 covered; `tcp_syncookies=1`. LAN, `tailscale0` and Docker bridges allowed.
4. **VPN: Tailscale** (`docs/tailscale.md`): admin from outside via the tailnet-only site `https://mighomeserver.tail308394.ts.net` (the existing `100.64.0.0/10` admin rule lets `/admin` through; `/hangfire` stays home-network-only because Authelia works only on the DuckDNS names). SSH is not forwarded.
5. **Incident playbook**: `docs/runbooks/ddos.md`.

Still open: a reboot test to confirm the firewall, CrowdSec bouncer and Docker all come back correctly.

### Phase 4: abuse and admin (app part done 2026-12-05, on `feature/homeserver`, not yet released)

1. **Email confirmation** (F9, decision 3): Brevo SMTP relay through MailKit (`Email__*` settings). With an SMTP host set, sign-in needs a confirmed address; a rate-limited, enumeration-safe resend endpoint; "forgot password" with a one-hour reset link (separate token provider); at most one account email per 5 minutes per account; an hourly Hangfire job deletes accounts unconfirmed after 48 h. Links put the token after `#` so it never reaches the server or Caddy's access log, and are built from `App__PublicUrl`, never from the request's Host header. The migration marks existing accounts confirmed.
2. **Two-step sign-in (TOTP)** (F10): any account can turn it on from the profile page (QR code, 10 recovery codes). The admin API and Hangfire need the Admin role **and** a two-factor sign-in (`amr=mfa`, kept across the 1-minute cookie re-validation); admins can't turn it off. Emergency switch `Auth__RequireAdminTwoFactor=false`.
3. **Audit log** of admin actions (grant/remove admin, suspend, restore, delete): `AdminAuditEntries` table, admin area → Audit log. Stores user names and ids, not email addresses.
4. **Geoblocking** (decision 4), done 2026-12-05 on the home server (homeserver repo `1a2b1b1`, `docs/savepoint.md`): Caddy with `caddy-maxmind-geolocation` and MaxMind GeoLite2-Country (updated twice a week), SavePoint site only. Allowed: EU-27 plus NO, IS, LI, CH, GB; home network and Tailscale always pass; unknown or failed lookups are refused (fail closed, Patrik's choice) with a short 403 explaining why. Still open: a check from a real foreign IP and from Hungarian mobile data.
5. Turnstile: not done (optional; email confirmation covers sign-up spam for now).

### Phase 5: monitoring, backups, verification (started 2026-12-05; results in [security-verification.md](security-verification.md))

1. Uptime Kuma (or similar) on the public URL; alerts on 5xx/429 spikes and disk space.
2. Scheduled encrypted `pg_dump` + `savepoint-data/keys`, kept off the server; one test restore.
3. Verify each phase:
   - `stress-test/` (k6) against a local copy: confirm limits return 429 and the server stays responsive.
   - OWASP ZAP baseline scan against a local/staging copy.
   - securityheaders.com and SSL Labs against the live site.
   - From mobile data: `/healthz` blocked, `/hangfire` and `/api/admin/*` blocked or behind Authelia.

---

## 6. Open decisions

1. ~~**Edge**~~: decided 2026-12-04, stay on DuckDNS (A3). Cloudflare Tunnel (A1) deferred, not rejected: revisit later or if a real attack happens. Free domain options for it: GitHub Student Developer Pack domain (free first year) or EU.org (free, slow approval); a subdomain won't work on Cloudflare's free plan.
2. ~~**Admin access**~~: decided 2026-12-04, `/hangfire*` and `/api/admin/*` (and the `/admin` pages) are LAN/VPN-only, blocked in Caddy for everyone else.
3. ~~**Sign-up**~~: done 2026-12-05 (Phase 4). Decided 2026-12-04, **email confirmation through a free sending service: Brevo** (free plan ~300 emails/day; lets you verify a single sender address, so it works without owning a domain. Resend and similar services need a verified domain, which DuckDNS can't provide). Needs: a Brevo account and SMTP key, a real `IEmailSender` instead of `NoOpEmailSender`, `RequireConfirmedEmail = true`, a resend-link endpoint (rate-limited), a password-reset flow (same sender), and a Hangfire job that deletes accounts left unconfirmed for 48 h. Turnstile (free bot check, no Cloudflare DNS needed) still open as an optional extra.
4. ~~**Audience**~~: done 2026-12-05 (Phase 4, EU/EEA/CH/UK). Decided 2026-12-04, **block visitors outside Hungary/EU** for the public site. Implement in Caddy (MaxMind GeoLite2 database, free account, auto-updated) or CrowdSec; LAN/VPN traffic exempt; return a short 403 page so blocked users know why.
