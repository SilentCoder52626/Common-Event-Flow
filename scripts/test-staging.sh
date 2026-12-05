#!/usr/bin/env bash
# Runs the end-to-end suite (journeys, accessibility, keyboard) against the deployed staging stack
# (scripts/deploy-staging.sh): the real images, nginx in front, staging settings. It creates test
# accounts and events in staging, as a tester would.
#   ./scripts/test-staging.sh            # every test
#   ./scripts/test-staging.sh booking    # one file; Playwright arguments pass through
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
ENV_FILE="$ROOT/deploy/staging.env"
[ -f "$ENV_FILE" ] || { echo "No deploy/staging.env: run scripts/deploy-staging.sh first." >&2; exit 1; }
set -a; source "$ENV_FILE"; set +a
URL="http://localhost:${WEB_PORT:-8088}"
export E2E_EXTERNAL=1 E2E_WEB_URL="$URL" E2E_API_URL="$URL" # the API is reached through the web server
export E2E_MAILPIT_URL="http://localhost:${MAILPIT_UI_PORT:-8026}"
export E2E_SUPERADMIN_EMAIL="$SUPERADMIN_EMAIL" E2E_SUPERADMIN_PASSWORD="$SUPERADMIN_PASSWORD"
cd "$ROOT/frontend"
npx playwright test "$@"
