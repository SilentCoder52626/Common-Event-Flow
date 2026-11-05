#!/usr/bin/env bash
# Applies pending EF Core migrations to the database in the API's configuration.
# Migrations are never applied automatically at startup (PRD §18.4); run this deliberately.
#   ./scripts/db-migrate.sh                 # apply all pending migrations
#   ./scripts/db-migrate.sh <MigrationName> # migrate up/down to a specific migration
set -euo pipefail
cd "$(dirname "$0")/../backend"
dotnet tool restore >/dev/null
dotnet ef database update ${1:-} -p src/EventFlow.Infrastructure -s src/EventFlow.Api
