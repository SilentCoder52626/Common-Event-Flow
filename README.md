# Common-Event-Flow
Event Booking System — see [EventFlow_Full_Project_Requirements.md](EventFlow_Full_Project_Requirements.md).

## Local development

Prerequisites: .NET 8 SDK, Docker Desktop, Node 20+.

```bash
./scripts/dev-setup.sh          # starts SQL Server, Redis, Mailpit; creates DB; generates appsettings.json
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
- `.env` and `backend/src/EventFlow.Api/appsettings.json` are gitignored. `scripts/dev-setup.sh`
  generates `appsettings.json` from `.env` (it keeps an existing file; pass `--force` to regenerate).
- `appsettings.Development.json` is committed and holds **non-secret defaults only**. It loads
  after `appsettings.json` and overrides it, so never put connection strings or secrets in it.
- Outside local dev, supply values through environment variables
  (`ConnectionStrings__Default`, `ConnectionStrings__Redis`) or a secret store.

Run tests: `cd backend && dotnet test`
