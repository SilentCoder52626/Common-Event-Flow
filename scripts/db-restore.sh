#!/usr/bin/env bash
# Restores a staging backup made by scripts/db-backup.sh.
#   ./scripts/db-restore.sh deploy/backups/EventFlow-<stamp>.bak                 restore as EventFlowRestoreTest (safe: a test restore)
#   ./scripts/db-restore.sh deploy/backups/EventFlow-<stamp>.bak --as SomeName   restore under another name
#   ./scripts/db-restore.sh deploy/backups/EventFlow-<stamp>.bak --replace [--media deploy/backups/media-<stamp>.tar.gz]
#       replace the live database (and images): stops the API and web app, restores, starts them again
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="eventflow-staging"
SQL="${PROJECT}-sqlserver-1"
COMPOSE=(docker compose -f "$ROOT/deploy/compose.staging.yml" --env-file "$ROOT/deploy/staging.env")
BAK="${1:?usage: db-restore.sh <backup.bak> [--as Name | --replace [--media file.tar.gz]]}"; shift
TARGET="EventFlowRestoreTest"; REPLACE=false; MEDIA=""
while [ $# -gt 0 ]; do
  case "$1" in
    --as) TARGET="$2"; shift 2 ;;
    --replace) TARGET="EventFlow"; REPLACE=true; shift ;;
    --media) MEDIA="$2"; shift 2 ;;
    *) echo "Unknown option $1" >&2; exit 2 ;;
  esac
done
[ -f "$BAK" ] || { echo "No such backup: $BAK" >&2; exit 1; }
case "$(cd "$(dirname "$BAK")" && pwd)" in
  "$ROOT/deploy/backups") ;;
  *) echo "Put the backup in deploy/backups/ first (the SQL Server container sees that folder)." >&2; exit 1 ;;
esac
FILE="/var/opt/mssql/backup/$(basename "$BAK")"
sqlcmd() { docker exec -i "$SQL" sh -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -I -b -h -1 -W -s "|"' ; }

# The backup's logical file names, to place the files under the target's own names.
# (A while-read loop rather than mapfile: macOS ships bash 3.2.)
MOVES=""
while IFS='|' read -r logical type; do
  [ -n "$logical" ] || continue
  ext=$([ "$type" = "L" ] && echo "_log.ldf" || echo ".mdf")
  MOVES="$MOVES, MOVE N'$logical' TO N'/var/opt/mssql/data/${TARGET}${ext}'"
done < <(printf "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'%s';\n" "$FILE" | sqlcmd | cut -d'|' -f1,3)

if $REPLACE; then
  read -r -p "Replace the LIVE staging database with $(basename "$BAK")? Type 'replace' to continue: " answer
  [ "$answer" = "replace" ] || { echo "Cancelled."; exit 1; }
  echo "Stopping the API and web app..."
  "${COMPOSE[@]}" stop web api
fi

echo "Restoring as $TARGET..."
sqlcmd <<SQL >/dev/null
SET NOCOUNT ON;
IF DB_ID(N'$TARGET') IS NOT NULL ALTER DATABASE [$TARGET] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
RESTORE DATABASE [$TARGET] FROM DISK = N'$FILE' WITH REPLACE, CHECKSUM, RECOVERY$MOVES;
ALTER DATABASE [$TARGET] SET MULTI_USER;
SQL

if $REPLACE && [ -n "$MEDIA" ]; then
  echo "Restoring uploaded images..."
  docker run --rm -v "${PROJECT}_media:/media" -v "$(cd "$(dirname "$MEDIA")" && pwd):/backup:ro" alpine:3.20 \
    sh -c "find /media -mindepth 1 -delete && tar xzf /backup/$(basename "$MEDIA") -C /media && chown -R 1654 /media"
fi

if $REPLACE; then
  echo "Starting the API and web app..."
  "${COMPOSE[@]}" up -d --wait --no-deps api web
fi
printf "SET NOCOUNT ON; SELECT CONCAT('Restored ', DB_NAME(DB_ID(N'%s')), ': ', (SELECT COUNT(*) FROM [%s].[identity].[Users]), ' accounts, ', (SELECT COUNT(*) FROM [%s].bookings.Bookings), ' bookings');\n" "$TARGET" "$TARGET" "$TARGET" | sqlcmd
