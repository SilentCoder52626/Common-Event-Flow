#!/usr/bin/env bash
# Runs the tests that need a real SQL Server (concurrency: racing bookings, expiry against payment
# callbacks) against the local Docker SQL Server from docker-compose. Each test creates its own
# throwaway database (EventFlowTest_<guid>) and drops it; the EventFlow database is not touched.
#   ./scripts/test-concurrency.sh            # the SQL Server tests only
#   ./scripts/test-concurrency.sh --all      # every backend test, SQL Server ones included
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
[ -f "$ROOT/.env" ] || { echo "No .env: run scripts/dev-setup.sh first." >&2; exit 1; }
set -a; source "$ROOT/.env"; set +a
[ "$(docker inspect -f '{{.State.Health.Status}}' eventflow-sqlserver-1 2>/dev/null)" = healthy ] \
  || { echo "SQL Server is not running: docker compose up -d" >&2; exit 1; }

export EVENTFLOW_TEST_SQL="Server=localhost,${SQL_PORT};User Id=sa;Password=${MSSQL_SA_PASSWORD};TrustServerCertificate=True;Encrypt=True"
cd "$ROOT/backend"
if [ "${1:-}" = "--all" ]; then
  dotnet test tests/EventFlow.UnitTests
else
  dotnet test tests/EventFlow.UnitTests --filter "Category=SqlServer"
fi
