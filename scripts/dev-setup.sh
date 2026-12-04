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

# Create or update the gitignored appsettings.json from the committed template
# (appsettings.dist.json):
#   - new file: template structure + real local values from .env + generated secrets
#   - existing file: your values are kept; settings added to the template since are merged in,
#     and any remaining CHANGE_ME secret is generated
#   - --force: rebuild the file from the template (discards local edits)
API_DIR="backend/src/EventFlow.Api"
python3 -I - "$API_DIR/appsettings.dist.json" "$API_DIR/appsettings.json" "${1:-}" <<'PY'
import base64, json, os, secrets, sys
dist_path, local_path, flag = sys.argv[1], sys.argv[2], sys.argv[3]
env = os.environ

with open(dist_path) as f:
    template = json.load(f)

fresh = flag == "--force" or not os.path.exists(local_path)
local = {} if fresh else json.load(open(local_path))

def merge_missing(defaults, target, path=""):
    """Copy keys missing from target; never overwrite existing values."""
    added = []
    for key, value in defaults.items():
        if key not in target:
            target[key] = value
            added.append(path + key)
        elif isinstance(value, dict) and isinstance(target[key], dict):
            added += merge_missing(value, target[key], path + key + ":")
    return added

added = merge_missing(template, local)
settings = local

def is_placeholder(value):
    return not isinstance(value, str) or not value or "CHANGE_ME" in value

conn = settings["ConnectionStrings"]
if fresh or is_placeholder(conn.get("Default")):
    conn["Default"] = (f"Server=localhost,{env['SQL_PORT']};Database=EventFlow;User Id=sa;"
                       f"Password={env['MSSQL_SA_PASSWORD']};TrustServerCertificate=True;Encrypt=True")
if fresh:
    conn["Redis"] = f"localhost:{env['REDIS_PORT']},abortConnect=false"
    settings["Smtp"]["Port"] = int(env["MAILPIT_SMTP_PORT"])

generated = []
if is_placeholder(settings["Jwt"].get("SigningKey")):
    settings["Jwt"]["SigningKey"] = base64.b64encode(secrets.token_bytes(48)).decode()
    generated.append("Jwt:SigningKey")
if is_placeholder(settings["Tickets"].get("TokenKey")):
    settings["Tickets"]["TokenKey"] = base64.b64encode(secrets.token_bytes(32)).decode()
    generated.append("Tickets:TokenKey")

# The first super administrator (seeded when the API starts). Shown once here; kept in the
# gitignored appsettings.json. Meets the password rules: upper, lower, digit, 10+ characters.
super_admin = settings.setdefault("SuperAdmin", {})
new_admin_password = None
if super_admin.get("Email") and is_placeholder(super_admin.get("Password")):
    new_admin_password = "Ea7" + secrets.token_urlsafe(18)
    super_admin["Password"] = new_admin_password
    generated.append("SuperAdmin:Password")

with open(local_path, "w") as f:
    json.dump(settings, f, indent=2)
    f.write("\n")

if fresh:
    print(f"Wrote {local_path} from the template.")
else:
    print(f"Updated {local_path}: added {', '.join(added) or 'nothing'}; generated {', '.join(generated) or 'nothing'}.")
if new_admin_password:
    print(f"Super administrator: {super_admin['Email']} / {new_admin_password}")
    print("  Created when the API next starts (or run: dotnet run --project src/EventFlow.Api -- seed).")
    print(f"  The password stays in {local_path}.")
PY

"$ROOT/scripts/db-migrate.sh"

echo "Done. Mailpit UI: http://localhost:${MAILPIT_UI_PORT}"
