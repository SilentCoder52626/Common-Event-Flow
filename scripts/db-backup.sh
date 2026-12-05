#!/usr/bin/env bash
# Backs up staging: a full, compressed, checksummed database backup (verified after writing) and
# the uploaded event images. Files land in deploy/backups/ (gitignored); copy them off the host.
#   ./scripts/db-backup.sh
# Restore with scripts/db-restore.sh. See docs/runbook.md for schedule and retention.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="eventflow-staging"
SQL="${PROJECT}-sqlserver-1"
DB="${DB:-EventFlow}"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
OUT="$ROOT/deploy/backups"
mkdir -p "$OUT"

sqlcmd() { docker exec -i "$SQL" sh -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -I -b -h -1 -W' ; }

echo "Backing up database $DB..."
FILE="/var/opt/mssql/backup/${DB}-${STAMP}.bak" # deploy/backups on the host
sqlcmd <<SQL >/dev/null
SET NOCOUNT ON;
BACKUP DATABASE [$DB] TO DISK = N'$FILE' WITH COMPRESSION, CHECKSUM, INIT, NAME = N'$DB full $STAMP';
RESTORE VERIFYONLY FROM DISK = N'$FILE' WITH CHECKSUM;
SQL

echo "Archiving uploaded images..."
docker run --rm -v "${PROJECT}_media:/media:ro" -v "$OUT:/backup" alpine:3.20 \
  tar czf "/backup/media-${STAMP}.tar.gz" -C /media .

ls -lh "$OUT/${DB}-${STAMP}.bak" "$OUT/media-${STAMP}.tar.gz" | awk '{print "  " $5 "  " $9}'
echo "Done. Keep copies off this host (see docs/runbook.md)."
