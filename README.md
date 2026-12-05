# Common-Event-Flow
Event Booking System — see [EventFlow_Full_Project_Requirements.md](EventFlow_Full_Project_Requirements.md).

## Local development

Prerequisites: .NET 8 SDK, Docker Desktop, Node 20.19+.

```bash
./scripts/dev-setup.sh          # starts SQL Server, Redis, Mailpit; creates DB; generates appsettings.json; migrates

# terminal 1: API on http://localhost:5246
cd backend && dotnet run --project src/EventFlow.Api

# terminal 2: web app on http://localhost:5173 (proxies /api and /health to the API)
cd frontend && npm install && npm run dev
```

| Service    | Address                                  |
|------------|------------------------------------------|
| Web app    | http://localhost:5173                    |
| API        | http://localhost:5246                    |
| Swagger    | `/swagger`                               |
| Health     | `/health/live`, `/health/ready`          |
| SQL Server | `localhost,14333` (user `sa`, password in `.env`) |
| Redis      | `localhost:6379`                         |
| Mailpit UI | http://localhost:8025 (SMTP on 1025)     |

Secrets are never committed:
- `backend/src/EventFlow.Api/appsettings.dist.json` is the committed template: the full settings
  structure with **dummy credentials** (`CHANGE_ME`). Add every new setting here.
- `backend/src/EventFlow.Api/appsettings.json` holds the real values and is gitignored.
  `scripts/dev-setup.sh` generates it from the template and `.env` (it keeps an existing file;
  pass `--force` to regenerate). Without the script: `cp appsettings.dist.json appsettings.json`
  and replace the dummy values.
- `.env` is gitignored too.
- Outside local dev, supply values through environment variables
  (`ConnectionStrings__Default`, `ConnectionStrings__Redis`) or a secret store.

Run tests: `cd backend && dotnet test`

The concurrency tests (many people racing for the last places, reservation expiry racing payment
confirmations) need a real SQL Server, so `dotnet test` skips them. Run them against the Docker
SQL Server with `./scripts/test-concurrency.sh` (or `--all` for every test). Each test creates its
own throwaway database and drops it afterwards; your `EventFlow` database is not touched. CI runs
them in a separate job against its own SQL Server.

End-to-end smoke tests (Playwright) run the main journeys in a real browser against the production
build: sign-up with email verification, an organizer creating and publishing an event, free and
paid booking (test payment gateway), check-in, and an administrator hiding an event. Each test also
fails if the browser blocks anything under the web app's content policy. Run them with
`./scripts/test-e2e.sh` (or `npm run test:e2e` in `frontend`; add `--headed` to watch). They use
their own database, `EventFlowE2E`, rebuilt on every run, and need Docker's SQL Server, Redis and
Mailpit running. CI runs them on every push.

### Frontend

React 19 + TypeScript + Vite, MUI v7, TanStack Router (file-based routes in `src/routes`) and
TanStack Query, axios, react-hook-form + zod. Conventions: `.claude/skills/frontend-dev-guidelines`.

| Command | Does |
|---|---|
| `npm run dev` | Dev server with the API proxy (`VITE_API_PROXY_TARGET` overrides the backend URL) |
| `npm test` | Vitest unit and component tests |
| `npm run lint` / `npm run typecheck` / `npm run format` | ESLint, TypeScript, Prettier |
| `npm run build` | Production build into `dist/` |

`src/routeTree.gen.ts` is generated from `src/routes` by the router plugin and is committed;
commit it whenever you add or rename a route (CI checks this).

### Continuous integration

`.github/workflows/ci.yml` runs on every push to `main` and every pull request, with two jobs:
- **Backend:** restore → `dotnet format --verify-no-changes` → Release build (warnings are errors) →
  unit tests (results + coverage uploaded as artifacts) → vulnerable-package scan.
- **Frontend:** `npm ci` → typecheck → lint → Prettier check → Vitest → build →
  route-tree drift check → `npm audit`.

Run the same checks locally before pushing (from `backend/`):

```bash
dotnet format EventFlow.sln            # fix formatting (CI only verifies)
CI=true dotnet build -c Release        # warnings fail the build, as in CI
dotnet test
../scripts/check-vulnerable-packages.sh
```

Code style lives in `.editorconfig`; shared compiler settings in `backend/Directory.Build.props`.

### Deploying

Production images and a staging deployment live in `backend/Dockerfile`, `frontend/Dockerfile` and
`deploy/`. `./scripts/deploy-staging.sh` builds the images, applies migrations and starts staging at
http://localhost:8088; `./scripts/test-staging.sh` runs the browser suite against it.
`./scripts/db-backup.sh` and `./scripts/db-restore.sh` back up and restore it. The operations
runbook, [docs/runbook.md](docs/runbook.md), covers rollback, production settings, backups and
monitoring.

### Roles and the super administrator

Every account has exactly one role:

| Role | Who | Can |
|---|---|---|
| `User` | everyone who signs up | book, organize events, manage their own account |
| `Admin` | platform staff | the admin area: moderation, lookups, refunds, settings, audit log |
| `SuperAdmin` | the platform's owner | everything an admin can, plus make accounts admins or regular users |

**The first super administrator is seeded from configuration** (`SuperAdmin:Email`, `Name`,
`Password`). `scripts/dev-setup.sh` generates the password into the gitignored
`appsettings.json` and prints it once. The seeder runs when the API starts and is safe to repeat.
It also gives any account without a role the `User` role. It never uses a `CHANGE_ME` password,
and it never changes the password of an account that already exists. To run it on its own, for
example after migrating in a deployment:

```bash
cd backend
dotnet run --project src/EventFlow.Api -- seed
```

In the web app, a super administrator changes roles under **Administration → Accounts**, with a
reason that is audited. `SuperAdmin` itself is only given by the seeder or by someone with server
access:

```bash
dotnet run --project src/EventFlow.Api -- set-role someone@example.com Admin   # User | Admin | SuperAdmin
dotnet run --project src/EventFlow.Api -- grant-admin someone@example.com
dotnet run --project src/EventFlow.Api -- revoke-admin someone@example.com
```

Admin access is checked against the database on every admin request, so removing a role or
suspending an account works at once. The web app shows the new menu after the person's next
sign-in or token refresh (≤ 15 minutes).

### Database migrations

Migrations live in `backend/src/EventFlow.Infrastructure/Persistence/Migrations` and are **never**
applied on startup. `dotnet-ef` is pinned in `backend/.config/dotnet-tools.json` (run `dotnet tool restore`).

```bash
# add a migration (from backend/)
dotnet ef migrations add <Name> -p src/EventFlow.Infrastructure -s src/EventFlow.Api -o Persistence/Migrations
# apply
./scripts/db-migrate.sh
```
