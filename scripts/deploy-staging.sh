#!/usr/bin/env bash
# Builds the production images and (re)deploys staging with them:
#   ./scripts/deploy-staging.sh            build from the working tree, migrate, start, check
#   TAG=<tag> ./scripts/deploy-staging.sh --no-build   run images already built (e.g. roll back)
# Order: dependencies -> migrations (stop on failure) -> API -> web -> post-deploy checks.
# See docs/runbook.md for rollback, backups and monitoring.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
ENV_FILE="$ROOT/deploy/staging.env"
COMPOSE=(docker compose -f "$ROOT/deploy/compose.staging.yml" --env-file "$ENV_FILE")
BUILD=true
[ "${1:-}" = "--no-build" ] && BUILD=false

# ---- Settings: create staging.env on the first deploy, with generated secrets -----------------
python3 -I - "$ROOT/deploy/staging.env.example" "$ENV_FILE" <<'PY'
import base64, os, secrets, sys
example, target = sys.argv[1], sys.argv[2]
lines = open(target).read().splitlines() if os.path.exists(target) else open(example).read().splitlines()
gen = {
    "MSSQL_SA_PASSWORD": lambda: "Sql7" + secrets.token_urlsafe(18),  # SQL Server: upper, lower, digit, 8+
    "JWT_SIGNING_KEY": lambda: base64.b64encode(secrets.token_bytes(48)).decode(),
    "TICKETS_TOKEN_KEY": lambda: base64.b64encode(secrets.token_bytes(32)).decode(),
    "SUPERADMIN_PASSWORD": lambda: "Ea7" + secrets.token_urlsafe(18),
}
out, made = [], []
for line in lines:
    key, sep, value = line.partition("=")
    if sep and key in gen and "CHANGE_ME" in value:
        line = f"{key}={gen[key]()}"
        made.append(key)
    out.append(line)
old = os.umask(0o077)
open(target, "w").write("\n".join(out) + "\n")
os.umask(old)
os.chmod(target, 0o600)
print(f"Settings: {target}" + (f" (generated {', '.join(made)})" if made else ""))
PY

TAG="${TAG:-$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo staging)$(git -C "$ROOT" diff --quiet 2>/dev/null || echo -dirty)}"
export TAG
# Keep TAG in staging.env in step, so plain `docker compose` commands use the deployed images.
sed -i.bak "s/^TAG=.*/TAG=$TAG/" "$ENV_FILE" && rm -f "$ENV_FILE.bak"

# ---- Images -------------------------------------------------------------------------------------
if $BUILD; then
  echo "Building images $TAG..."
  docker build -q --target migrator -t "eventflow-migrator:$TAG" "$ROOT/backend" >/dev/null
  docker build -q --target api -t "eventflow-api:$TAG" "$ROOT/backend" >/dev/null
  docker build -q -t "eventflow-web:$TAG" "$ROOT/frontend" >/dev/null
fi

# ---- Deploy -------------------------------------------------------------------------------------
echo "Starting dependencies..."
"${COMPOSE[@]}" up -d --wait sqlserver redis mailpit
echo "Applying migrations..."
"${COMPOSE[@]}" run --rm migrate
echo "Starting the API and the web app..."
"${COMPOSE[@]}" up -d --wait --no-deps api web
"${COMPOSE[@]}" up -d --no-deps migrate >/dev/null 2>&1 || true # record the completed migration run for depends_on

# ---- Post-deploy checks -------------------------------------------------------------------------
set -a; source "$ENV_FILE"; set +a
URL="http://localhost:${WEB_PORT:-8088}"
fail() { echo "CHECK FAILED: $1" >&2; exit 1; }
[ "$(curl -s -o /dev/null -w '%{http_code}' "$URL/health/ready")" = 200 ] || fail "API not ready behind the web server"
curl -s -D - -o /dev/null "$URL/" | grep -qi "^content-security-policy: .*frame-ancestors 'none'" || fail "web app content policy header missing"
[ "$(curl -s -o /dev/null -w '%{http_code}' "$URL/api/v1/events")" = 200 ] || fail "public events API not answering"
[ "$(curl -s -o /dev/null -w '%{http_code}' "$URL/api/v1/users/me")" = 401 ] || fail "protected endpoint not refusing anonymous calls"
[ "$(curl -s -o /dev/null -w '%{http_code}' "$URL/some/deep/link")" = 200 ] || fail "deep links do not reach the app"
# (Unknown paths return the app's page, so look for an actual API description.)
! curl -s "$URL/swagger/v1/swagger.json" | grep -q '"openapi"' || fail "API docs exposed outside development"

echo
echo "Staging is up: $URL  (images $TAG)"
echo "Super administrator: $SUPERADMIN_EMAIL (password in deploy/staging.env)"
echo "Staging email: http://localhost:${MAILPIT_UI_PORT:-8026}"
