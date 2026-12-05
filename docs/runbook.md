# Operations runbook

How CommonEventFlow is built, deployed, backed up and watched. Staging runs with
`deploy/compose.staging.yml` on one host. Production uses the same images; the differences are
listed under [Production](#production).

## Layout

```
browser ──HTTPS──▶ TLS terminator / load balancer (production)
                     │
                     ▼
             web  (nginx, eventflow-web)          serves the app; /api and /health ──▶ api
                     │
                     ▼
             api  (ASP.NET Core, eventflow-api)   + background jobs; media volume /app/storage
              │         │          │
         SQL Server   Redis      SMTP
```

| Image | From | Runs as | Health |
|---|---|---|---|
| `eventflow-web` | `frontend/Dockerfile` (nginx-unprivileged) | non-root, port 8080 | `GET /` |
| `eventflow-api` | `backend/Dockerfile`, target `api` | user `app` (1654), port 8080 | `GET /health/live` |
| `eventflow-migrator` | `backend/Dockerfile`, target `migrator` | user `app` | exits 0 when migrations are applied |

Images carry no settings or secrets: everything comes from environment variables.

## Deploying

```bash
./scripts/deploy-staging.sh      # build from the working tree, migrate, start, check
./scripts/test-staging.sh        # optional: the full browser suite against what was deployed
```

The deploy script:

1. Creates `deploy/staging.env` on the first run and generates its secrets. The file is gitignored
   and readable only by you; keep a copy in your password manager.
2. Builds the three images, tagged with the commit (`-dirty` when there are uncommitted changes).
3. Starts SQL Server, Redis and Mailpit, and waits until they are healthy.
4. Runs the migrator. **If migrations fail, it stops here and the running version stays up.**
5. Starts the API, then the web app, each only once the one before is healthy.
6. Checks that:
   - the API is ready behind the web server;
   - the web app's security headers are present;
   - public and protected endpoints answer correctly;
   - deep links reach the app;
   - the API docs are not exposed.

The super administrator is created on the first start from `SUPERADMIN_EMAIL` and
`SUPERADMIN_PASSWORD` (see the README's roles section).

### Rolling back

Images are kept by tag, so a rollback is starting the previous one:

```bash
docker images eventflow-api                          # find the previous tag
TAG=<previous> ./scripts/deploy-staging.sh --no-build
```

The migrator of an older tag does nothing on a newer database, because migrations only move
forward. So **every migration must work with the previous release** (expand, then contract):

- **Adding** columns or tables is safe. New non-null columns need a default.
- **Removing or renaming** needs two releases: release 1 stops using the column, release 2 drops it.
- **Data fixes** belong in a migration and must be safe to run once and only once.

If a migration itself must be undone, restore the backup taken before the deploy (below). Do not
hand-edit the schema.

## Production

Production uses the same images. It changes these settings, and it needs these things around it:

| Concern | Staging | Production |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Staging` | `Production`: the simulated payment provider is refused whatever the settings, and eSewa's test endpoints are refused |
| TLS | none (local) | A load balancer or reverse proxy terminates HTTPS and forwards to `web:8080`. HSTS is already sent |
| Payments | `simulated` | `Payments__EnabledProviders__0=esewa` with live `Payments__Esewa__*` credentials from the secret store |
| SQL Server | Developer edition, `sa` | Licensed edition (or a managed SQL service). The API uses a login with read/write rights only; the migrator uses a login allowed to change the schema |
| Email | Mailpit | Real SMTP (`SMTP_*`), with SPF/DKIM set up for the sending domain |
| Rate limits | raised for testers | the defaults (leave `RATE_LIMIT_*` unset) |
| `ReverseProxy__KnownNetworks__0` | `172.28.10.0/24` | The network the web containers run in; nothing else may reach the API |
| Media | Docker volume | A volume that is backed up, or object storage |
| Secrets | `deploy/staging.env` | A secret store (Key Vault, AWS Secrets Manager, Docker or Kubernetes secrets), never files on disk |

Running more than one API instance works: sessions, data protection keys, settings and caches
live in SQL Server and Redis. The background jobs are safe to run on every instance, because
releases happen exactly once. Uploaded images must then live on shared storage.

## Backups

```bash
./scripts/db-backup.sh       # database (compressed, checksummed, verified) + uploaded images
```

Backups land in `deploy/backups/` on the host. **Copy them off the host**, for example to object
storage with versioning and a retention lock.

| | Recommendation |
|---|---|
| Full backup | Daily (cron or a scheduled task running `db-backup.sh`) |
| Before every deploy | Yes (it is the rollback for a bad migration) |
| Keep | 7 daily, 4 weekly, 12 monthly |
| Point-in-time recovery | For production, use the full recovery model with log backups every 15 minutes, or a managed SQL service that provides it |
| Test restore | Monthly, and after any change to the backup set-up |

### Restoring

```bash
# Test restore: into EventFlowRestoreTest, alongside the live database (do this monthly)
./scripts/db-restore.sh deploy/backups/EventFlow-<stamp>.bak

# Real restore: replaces the live database and images; stops the app around it
./scripts/db-restore.sh deploy/backups/EventFlow-<stamp>.bak --replace --media deploy/backups/media-<stamp>.tar.gz
```

The script prints the restored account and booking counts; compare them with what you expect. A
real restore loses everything after the backup was taken. Payments made since then still exist at
the provider, so check the admin area's **Payments and refunds** page afterwards.

## Monitoring

| Signal | Where | Alert when |
|---|---|---|
| Liveness | `GET /health/live`; Docker restarts the container if it fails | Docker restarts it repeatedly |
| Readiness | `GET /health/ready`: JSON with `sqlserver`, `redis` and `jobs` | Status is `Unhealthy` (a dependency is down) for 2 minutes |
| Background jobs | The `jobs` check is `Degraded` when a job has not completed in three of its intervals (at least 2 minutes) or failed 3 runs in a row | Any `Degraded` for 10 minutes: unpaid holds are not being released, or emails are not going out |
| Errors | Logs at level `Error` (JSON, one event per line, with `@tr` trace id and `RequestPath`) | More than a handful in 5 minutes |
| Response times | Request log `Elapsed` (ms) per `RequestPath` | p95 above 1 s for 10 minutes |
| Payments needing a person | Admin area, **Payments and refunds** (or `GET /api/v1/admin/payments/exceptions`) | Any item in "Decide what to do" or "Refunds that failed" |
| Email delivery | Logs "Gave up on … notification" | Any |
| Disk | The host's volumes (SQL data, backups, media) | Above 80% |

Readiness example:

```json
{"status":"Healthy","totalDurationMs":4,"checks":[{"name":"sqlserver","status":"Healthy","durationMs":3},{"name":"redis","status":"Healthy","durationMs":1},{"name":"jobs","status":"Healthy","durationMs":0}]}
```

Logs are written to stdout as compact JSON outside development. Ship them with the platform's log
driver to the log service. A user's report quotes a "Reference", which is the request's trace id;
search the logs for it.

## Rotating secrets

| Secret | Effect of changing it | How |
|---|---|---|
| `JWT_SIGNING_KEY` | Access tokens stop working. People stay signed in through their refresh cookie (one silent refresh) | Change it and redeploy |
| `TICKETS_TOKEN_KEY` | **Every issued ticket's QR code stops scanning.** Manual check-in by name or code still works | Only if it has leaked, and preferably not just before an event |
| `MSSQL_SA_PASSWORD` | The database login | Change it in SQL Server first, then in the settings, then redeploy |
| `SUPERADMIN_PASSWORD` | Used only when the account is first created | Change the password through "Forgot password" instead |
| eSewa secret key | Payments fail until both sides match | Coordinate with eSewa |

## When things go wrong

- **The API container keeps restarting:** run `docker compose -f deploy/compose.staging.yml --env-file deploy/staging.env logs api`. A settings error names the missing or invalid setting at startup.
- **"Seeding skipped" in the logs:** the database is not migrated. Run the deploy again, or `docker compose ... run --rm migrate`.
- **Readiness is `Unhealthy`:** look at which check failed, then that container's logs.
- **People are refused sign-in with "too many attempts" from many places at once:** check that `ReverseProxy__KnownNetworks__0` matches the web containers' network. Without it, every request seems to come from the proxy and shares one limit.
- **A payment was taken but the booking is not confirmed:** the reconciliation job re-checks open payments every minute. If the payment still shows in "Payments still open" after an hour, check it with the provider.
