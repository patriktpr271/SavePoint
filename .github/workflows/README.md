# Workflows

| File | Runs on | What it does |
|---|---|---|
| `ci.yml` | every push, PRs to `main`, manual | Backend: restore, build with warnings as errors, unit + integration tests, fail on vulnerable NuGet packages. Frontend: `npm ci`, lint, tests, build, `npm audit --audit-level=high`. Image: Docker build (not pushed) and a Trivy scan (HIGH/CRITICAL, fixed ones only). |
| `release.yml` | tags `v*` | Runs all of CI, then builds the image, scans it with Trivy and only then pushes `ghcr.io/patriktpr271/savepoint` as `<version>`, `sha-<short sha>` and `stable`. |
| `../dependabot.yml` | weekly | Update PRs for NuGet, npm, Docker base images and the actions themselves. |

Every action is pinned to a full commit SHA (the version is in the comment next to it); Dependabot keeps them current. Jobs get read-only access except the push step, which needs `packages: write`.

## Releasing

```bash
git tag v1.0.1
git push origin v1.0.1
```

The home server pulls `:stable` every 5 minutes and rolls back on its own if the new container doesn't become healthy (see `docs/homeserver.md`). The GHCR package must be public so the server can pull it without logging in.

Database migrations must stay backward compatible (add, don't rename or drop), because a rollback runs the previous image against the migrated database.
