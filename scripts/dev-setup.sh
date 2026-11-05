#!/usr/bin/env bash
# Local development bootstrap:
#   1. starts Docker dependencies (SQL Server, Redis, Mailpit)
#   2. creates the EventFlow database if missing
#   3. generates backend/src/EventFlow.Api/appsettings.json (gitignored) from appsettings.dist.json
#   4. applies EF Core migrations
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

[ -f .env ] || { cp .env.example .env; echo "Created .env from .env.example"; }
set -a; source .env; set +a

docker compose up -d
echo "Waiting for SQL Server to become healthy..."
for _ in $(seq 1 60); do
  [ "$(docker inspect -f '{{.State.Health.Status}}' eventflow-sqlserver-1 2>/dev/null)" = healthy ] && break
  sleep 3
done

docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b \
  -Q "IF DB_ID('EventFlow') IS NULL CREATE DATABASE EventFlow;"

# Generate the gitignored appsettings.json from the committed template (appsettings.dist.json),
# filling in real local values from .env. An existing file is kept (it may contain your edits);
# pass --force to regenerate it.
API_DIR="backend/src/EventFlow.Api"
SETTINGS="$API_DIR/appsettings.json"
if [ -f "$SETTINGS" ] && [ "${1:-}" != "--force" ]; then
  echo "$SETTINGS already exists; leaving it unchanged (use --force to regenerate)."
else
  python3 - "$API_DIR/appsettings.dist.json" "$SETTINGS" <<'PY'
import json, os, sys
env = os.environ
with open(sys.argv[1]) as f:
    settings = json.load(f)
settings["ConnectionStrings"]["Default"] = (
    f"Server=localhost,{env['SQL_PORT']};Database=EventFlow;User Id=sa;"
    f"Password={env['MSSQL_SA_PASSWORD']};TrustServerCertificate=True;Encrypt=True")
settings["ConnectionStrings"]["Redis"] = f"localhost:{env['REDIS_PORT']},abortConnect=false"
settings["Smtp"]["Port"] = int(env["MAILPIT_SMTP_PORT"])
with open(sys.argv[2], "w") as f:
    json.dump(settings, f, indent=2)
    f.write("\n")
PY
  echo "Wrote $SETTINGS from appsettings.dist.json"
fi

"$ROOT/scripts/db-migrate.sh"

echo "Done. Mailpit UI: http://localhost:${MAILPIT_UI_PORT}"
