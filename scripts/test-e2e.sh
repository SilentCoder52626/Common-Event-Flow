#!/usr/bin/env bash
# End-to-end smoke tests (Playwright) for the main journeys, against the production build of the
# web app and the real API, SQL Server, Redis and Mailpit from docker-compose.
#   ./scripts/test-e2e.sh                 # run every journey (headless)
#   ./scripts/test-e2e.sh --headed        # watch them in a browser window
#   ./scripts/test-e2e.sh booking.spec    # one file; any Playwright arguments pass through
# The API gets its own database, EventFlowE2E, rebuilt from the migrations on every run: your
# EventFlow database is not touched. Mailpit is shared; the tests use addresses unique to the run.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
if [ -f "$ROOT/.env" ]; then set -a; source "$ROOT/.env"; set +a; fi
: "${SQL_PORT:?Set SQL_PORT (scripts/dev-setup.sh writes .env)}" "${MSSQL_SA_PASSWORD:?Set MSSQL_SA_PASSWORD}"
REDIS_PORT="${REDIS_PORT:-6379}"; MAILPIT_SMTP_PORT="${MAILPIT_SMTP_PORT:-1025}"; MAILPIT_UI_PORT="${MAILPIT_UI_PORT:-8025}"
API_PORT="${E2E_API_PORT:-5399}"

key() { python3 -I -c "import base64,secrets;print(base64.b64encode(secrets.token_bytes($1)).decode())"; }
export ASPNETCORE_ENVIRONMENT=Development # the simulated payment provider is never offered in Production
export ASPNETCORE_URLS="http://localhost:${API_PORT}"
export ConnectionStrings__Default="Server=localhost,${SQL_PORT};Database=EventFlowE2E;User Id=sa;Password=${MSSQL_SA_PASSWORD};TrustServerCertificate=True;Encrypt=True"
export ConnectionStrings__Redis="localhost:${REDIS_PORT},abortConnect=false"
export Jwt__SigningKey="$(key 48)" Tickets__TokenKey="$(key 32)"
export App__WebBaseUrl="http://localhost:4173"
export Smtp__Host=localhost Smtp__Port="${MAILPIT_SMTP_PORT}" Smtp__Security=None Smtp__Username= Smtp__Password=
export Smtp__FromAddress="${Smtp__FromAddress:-noreply@eventflow.local}"
export Payments__EnabledProviders__0=simulated
export RateLimiting__Enabled=false # every journey signs people up from one address; limits have their own tests
export SuperAdmin__Email="superadmin@e2e.test" SuperAdmin__Name="E2E Owner"
export SuperAdmin__Password="Ea7$(python3 -I -c 'import secrets;print(secrets.token_urlsafe(18))')"
export E2E_API_URL="http://localhost:${API_PORT}" E2E_WEB_URL="http://localhost:4173" E2E_MAILPIT_URL="http://localhost:${MAILPIT_UI_PORT}"
export E2E_SUPERADMIN_EMAIL="$SuperAdmin__Email" E2E_SUPERADMIN_PASSWORD="$SuperAdmin__Password"

echo "Rebuilding the EventFlowE2E database from the migrations..."
cd "$ROOT/backend"
dotnet tool restore >/dev/null
dotnet ef database drop --force -p src/EventFlow.Infrastructure -s src/EventFlow.Api >/dev/null
dotnet ef database update -p src/EventFlow.Infrastructure -s src/EventFlow.Api >/dev/null
dotnet build src/EventFlow.Api -v q -nologo >/dev/null

cd "$ROOT/frontend"
npx playwright test "$@"
