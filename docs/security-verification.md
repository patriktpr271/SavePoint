# SavePoint security verification

Phase 5 of [security-plan.md](security-plan.md): checking that the protections from phases 0–4 actually work on the live site (`https://savepoint.homemig.duckdns.org`, release `v1.0.2`). Server-side items are done in the homeserver repo (`~/homeserver`) and documented there; this file records their results.

## Automated checks (every push, `.github/workflows/ci.yml`)

| Check | Result (2026-12-05, `v1.0.2`) |
|---|---|
| Backend build with warnings as errors | pass, 0 warnings |
| Unit tests | 81 pass |
| Integration tests (incl. CSRF, rate limits, lockout, email confirmation, password reset, two-step sign-in, admin two-factor policy, audit log, unconfirmed-account clean-up) | 64 pass |
| Vulnerable NuGet packages (incl. transitive) | none |
| `npm audit --audit-level=high` | 0 vulnerabilities |
| Frontend lint and tests | pass, 29 tests |
| Trivy scan of the image (HIGH/CRITICAL, fixable) | pass (release workflow) |

## Live site, checked from the home network (2026-12-05)

| Check | Expected | Result |
|---|---|---|
| Security headers on `/` | HSTS, nosniff, `X-Frame-Options: DENY`, Referrer-Policy, Permissions-Policy, CSP; no `Server` header | pass |
| `http://` | permanent redirect to `https://` | pass (308) |
| TLS 1.0 / 1.1 | refused | pass |
| TLS 1.2 / 1.3 | accepted | pass (ECDHE-ECDSA-AES128-GCM / TLS_AES_128_GCM) |
| Certificate | valid, Let's Encrypt | pass (until 2027-03-02, renewed automatically) |
| Raw IP on 443 | no answer | pass |
| CSP (report-only) on `/`, `/videogames`, game details | no violations | pass: IGDB covers load, the theme script hash matches. Next: switch to enforcing |

## Server side and checks from outside

Handed to the homeserver repo on 2026-12-05, then put on hold the same day while Patrik thinks it through; nothing on the server has changed yet. Results are filled in once the work goes ahead.

| Item | Status |
|---|---|
| CSP switched from report-only to enforcing | open |
| External uptime monitor (EU probe locations because of the geoblocking; phone alert) | open |
| Alerts on 5xx / 429 spikes and CrowdSec ban surges | open |
| Daily encrypted off-server backup (database + sign-in keys), alert when older than 36 h | open |
| Test restore into a throwaway stack | open |
| Load test against the restored copy (k6, ~50 users): 429s, no 5xx, other services responsive | open |
| From outside: `/healthz` 404; `/admin`, `/api/admin/*`, `/hangfire` 403; non-EU 403; auth burst → 429 | open |
| Phone check from Hungarian mobile data | open (Patrik) |
| OWASP ZAP baseline scan | open (optional) |

## Not covered

- **Volumetric DDoS**: a flood that fills the home line can't be stopped by anything on the server (accepted risk, see the security plan, layer A). The playbook is `docs/runbooks/ddos.md` in the homeserver repo.
- **Cloudflare Turnstile** on sign-up: not done; email confirmation covers sign-up spam for now.
- The old `stress-test/` folder targets the former Kubernetes/AWS setup and isn't used.
