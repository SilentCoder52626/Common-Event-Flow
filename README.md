# Common-Event-Flow
Event Booking System — see [EventFlow_Full_Project_Requirements.md](EventFlow_Full_Project_Requirements.md).

## Local development

Prerequisites: .NET 8 SDK, Docker Desktop, Node 20+.

```bash
./scripts/dev-setup.sh          # starts SQL Server, Redis, Mailpit; creates DB; generates appsettings.json; migrates
cd backend
dotnet run --project src/EventFlow.Api
```

| Service    | Address                                  |
|------------|------------------------------------------|
| API        | http://localhost:5xxx (see console)      |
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

### Continuous integration

`.github/workflows/ci.yml` runs on every push to `main` and every pull request:
restore → `dotnet format --verify-no-changes` → Release build (warnings are errors) →
unit tests (results + coverage uploaded as artifacts) → vulnerable-package scan.

Run the same checks locally before pushing (from `backend/`):

```bash
dotnet format EventFlow.sln            # fix formatting (CI only verifies)
CI=true dotnet build -c Release        # warnings fail the build, as in CI
dotnet test
../scripts/check-vulnerable-packages.sh
```

Code style lives in `.editorconfig`; shared compiler settings in `backend/Directory.Build.props`.

### Database migrations

Migrations live in `backend/src/EventFlow.Infrastructure/Persistence/Migrations` and are **never**
applied on startup. `dotnet-ef` is pinned in `backend/.config/dotnet-tools.json` (run `dotnet tool restore`).

```bash
# add a migration (from backend/)
dotnet ef migrations add <Name> -p src/EventFlow.Infrastructure -s src/EventFlow.Api -o Persistence/Migrations
# apply
./scripts/db-migrate.sh
```
