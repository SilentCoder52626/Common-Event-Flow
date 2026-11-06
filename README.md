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

### Administrators

The first administrator can only be created by someone with access to the API's configuration
and database (there is no public "make me admin" endpoint). The user must already be registered:

```bash
cd backend
dotnet run --project src/EventFlow.Api -- grant-admin someone@example.com
dotnet run --project src/EventFlow.Api -- revoke-admin someone@example.com
```

The change reaches the user's access token at their next sign-in or token refresh (≤ 15 minutes).

### Database migrations

Migrations live in `backend/src/EventFlow.Infrastructure/Persistence/Migrations` and are **never**
applied on startup. `dotnet-ef` is pinned in `backend/.config/dotnet-tools.json` (run `dotnet tool restore`).

```bash
# add a migration (from backend/)
dotnet ef migrations add <Name> -p src/EventFlow.Infrastructure -s src/EventFlow.Api -o Persistence/Migrations
# apply
./scripts/db-migrate.sh
```
