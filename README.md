# CommonEventFlow

**An online platform for publishing events and taking bookings for them**: conferences, workshops,
webinars, classes, appointments, meetups and more. Anyone with an account can run an event. Anyone
can find one and book a place.

The README has two parts:

- **[What CommonEventFlow does](#what-commoneventflow-does)**: the features in plain language, for
  everyone.
- **[Developer guide](#developer-guide)**: the architecture, local setup, tests and deployment.

The full product specification is in
[EventFlow_Full_Project_Requirements.md](EventFlow_Full_Project_Requirements.md).

---

## What CommonEventFlow does

### In one minute

1. **An organizer creates an event**: what it is, when and where it happens (in person, online or
   both), and what people can book, such as tickets, time slots or both.
2. **They publish it.** It then appears in the public event listings, with its own page and link.
3. **Attendees find it, choose what they want and book.** Free events are confirmed straight away.
   Paid events take payment online (eSewa).
4. **Each attendee gets a digital ticket with a QR code**, kept in their account and confirmed by
   email.
5. **On the day, the organizer scans tickets** with a phone or laptop camera to check people in.
6. **Throughout, the organizer sees** bookings, sales, revenue and attendance, and can export the
   attendee list.

The platform never sells more places than exist. When many people try to book the last few places
at the same moment, each place goes to exactly one person.

### For people attending events

| You can | Details |
|---|---|
| **Browse and search events** | Search by keyword and filter by category, date, format (in person, online, hybrid) and price, free or paid. Featured events appear on the home page. |
| **See everything before booking** | Each event page shows the description, schedule, venue or online platform, photos, the organizer, prices, the places still left and the cancellation policy. |
| **Book tickets, time slots or both** | For example, a *General* ticket, or a *10:00–11:00* workshop session, or a VIP ticket *for* a specific session. You see the full price before you pay. |
| **Have your places held while you pay** | Places are reserved for you for a short time (15 minutes by default) while you finish paying, so nobody else can take them. |
| **Pay safely** | Pay with eSewa. Free events need no payment. You never pay twice for one booking, even if you click again or your connection drops. |
| **Get digital tickets** | Each ticket has a QR code. Open it from **My tickets**, add the event to your calendar or share the event page. |
| **Manage your bookings** | See every booking and its status, and cancel within the organizer's policy. Any refund follows the policy that applied when you booked. |
| **Stay informed** | Get emails and in-app notifications for confirmations, cancellations, refunds and event changes. |
| **Look after your account** | Verify your email, reset a forgotten password, update your profile and sign out of other devices. |

### For people running events

Every registered user can organize events. You don't need a separate account.

| You can | Details |
|---|---|
| **Create an organizer profile** | A public page about you or your organization, listing your events. |
| **Build an event step by step** | Add a title, description, category, dates and time zone, a venue (with map coordinates) or online meeting details, a cover image and a photo gallery. Save it as a draft, then publish, unpublish or cancel it. |
| **Choose how people book** | **Tickets only** (for example Early Bird, General, VIP or Student), **time slots only** (sessions or appointments) or **both together**. Each ticket and slot has its own price, capacity, sale dates and per-booking limits. |
| **Control capacity** | Set a limit for the whole event as well as for each ticket and slot. Sessions can share the event's capacity or each have their own. |
| **Ask attendees questions** | Collect details from the booker only or from every attendee, with short and long text, number and multiple-choice questions. |
| **Set a cancellation and refund policy** | Decide whether attendees may cancel, until when, and what share they get back (full, partial or none). Changing the policy never alters bookings already made. |
| **Check people in** | Scan QR codes with your device camera, or search by name, email, ticket code or booking number. The scanner warns about duplicate and invalid tickets, and a check-in made by mistake can be undone. |
| **Follow your event** | See a dashboard of bookings, sales and revenue, attendance and check-ins, and export the attendee list to a spreadsheet (CSV). |
| **Handle problems** | Cancel individual bookings if your policy allows it, close or cancel a session, or cancel the whole event. If you cancel the event, every attendee is notified and refunded automatically. |

### For platform administrators

| You can | Details |
|---|---|
| **Moderate events** | Hide or suspend events that break the rules, and choose which events are featured on the home page. |
| **Manage accounts** | Find users and suspend or reactivate them. A super administrator can also make people administrators. |
| **Support customers** | Look up any booking or payment, see its full history and issue refunds. |
| **Watch for problems** | Payments that need attention, such as unconfirmed or mismatched payments, appear in one list. |
| **Configure the platform** | Manage event categories and platform settings. |
| **Audit everything** | Every sensitive action is recorded: who did it, when and why. |

### Built to be trustworthy

- **No overbooking, no double charges.** Capacity is checked and reserved in one step, and repeated
  requests are recognized and handled once.
- **Unpaid reservations expire on their own.** Their places return to sale automatically.
- **Payments are double-checked.** Payments still unconfirmed are checked again with the provider
  in the background.
- **Secure by default.** It verifies email addresses, keeps sign-in sessions short-lived,
  rate-limits sign-in and booking attempts and signs every ticket QR code. Each person sees only
  what their role allows.
- **Accessible and responsive.** It works on phones, tablets and desktops, supports keyboard use and
  screen readers, and has light and dark themes.

### Roles at a glance

| Role | Who | Can |
|---|---|---|
| Visitor | anyone, without signing in | browse and search events, view event and organizer pages |
| User | everyone who signs up | book, organize their own events and manage their account |
| Admin | platform staff | everything above, plus moderation, support lookups, refunds, settings and the audit log |
| Super admin | the platform's owner | everything an admin can, plus give or remove admin rights |

---

## Developer guide

### Tech stack

| Layer | Technology |
|---|---|
| Backend API | .NET 8, ASP.NET Core with [FastEndpoints](https://fast-endpoints.com), ASP.NET Core Identity, JWT access tokens and refresh-token sessions |
| Data | SQL Server 2022 with Entity Framework Core migrations, and Redis for caching and rate limiting |
| Background work | Hosted jobs for reservation expiry, payment reconciliation, notification delivery and event cancellation |
| Payments | Provider abstraction: `simulated` (test gateway) and `esewa`, with webhooks, return URLs and verification |
| Email | SMTP (Mailpit locally) |
| Frontend | React 19, TypeScript, Vite, MUI v7, TanStack Router and Query, react-hook-form with zod |
| Quality | xUnit unit tests, SQL Server concurrency tests, Vitest, Playwright end-to-end and accessibility tests, GitHub Actions CI |
| Operations | Docker images, nginx, Serilog structured logs, health checks, an operations runbook |

### Project layout

```text
backend/
  src/
    EventFlow.Domain/          Entities, state machines and business rules (no dependencies)
    EventFlow.Application/     Use-case contracts, DTOs, validation
    EventFlow.Infrastructure/  EF Core, payments, email, jobs, caching, reporting
    EventFlow.Api/             HTTP endpoints (Features/*), auth, rate limiting, CLI commands
  tests/EventFlow.UnitTests/
frontend/
  src/routes/                  File-based routes (public, attendee, organizer, admin)
  src/features/                One folder per feature: components, hooks, API calls, types
  e2e/                         Playwright journeys
deploy/                        Staging deployment
docs/                          Runbook, security and accessibility checklists
scripts/                       Setup, migrations, tests, backups, deployment
```

All API routes are served under `/api`, grouped by feature: `auth`, `users`, `events`,
`organizer/events` (with tickets, slots, media, policy, check-ins and reports), `bookings`,
`payments`, `tickets`, `notifications` and `admin`. Swagger at `/swagger` documents every endpoint.
Errors use RFC 7807 problem details. Booking and payment requests accept an `Idempotency-Key`
header.

### Local development

Prerequisites: .NET 8 SDK, Docker Desktop, Node 20.19+.

```bash
./scripts/dev-setup.sh          # starts SQL Server, Redis, Mailpit; creates DB; generates appsettings.json; migrates

# terminal 1: API on http://localhost:5246
cd backend && dotnet run --project src/EventFlow.Api

# terminal 2: web app on http://localhost:5173 (proxies /api and /health to the API)
cd frontend && npm install && npm run dev
```

| Service    | Address                                  |
|------------|------------------------------------------|
| Web app    | http://localhost:5173                    |
| API        | http://localhost:5246                    |
| Swagger    | `/swagger`                               |
| Health     | `/health/live`, `/health/ready`          |
| SQL Server | `localhost,14333` (user `sa`, password in `.env`) |
| Redis      | `localhost:6379`                         |
| Mailpit UI | http://localhost:8025 (SMTP on 1025)     |

### Run the whole app in Docker

After `./scripts/dev-setup.sh` (which creates `.env` values, the database and `appsettings.json`):

```bash
docker compose --profile app up -d --build   # web app on http://localhost:8080
docker compose --profile app logs -f api     # follow the API
docker compose --profile app down            # stop it (data stays in the volumes)
```

This builds the production images, applies pending migrations, then starts the API and the web app
(nginx in front, forwarding `/api` to the API). The API reads every setting from
`backend/src/EventFlow.Api/appsettings.json`, mounted read-only, never baked into an image. Only
addresses that differ inside Docker are overridden in `docker-compose.yml`: SQL Server and Redis by
service name, and the web address. Container-only overrides of your own (for example
`Smtp__Host=mailpit` when `appsettings.json` sends mail to Mailpit on `localhost`) go in
`app.local.env` at the repository root (gitignored, optional). Set `WEB_PORT` in `.env` to use another
port. It shares the database with `dotnet run`, so both see the same data.

Secrets are never committed:
- `backend/src/EventFlow.Api/appsettings.dist.json` is the committed template: the full settings
  structure with **dummy credentials** (`CHANGE_ME`). Add every new setting here.
- `backend/src/EventFlow.Api/appsettings.json` holds the real values and is gitignored.
  `scripts/dev-setup.sh` generates it from the template and `.env` (it keeps an existing file;
  pass `--force` to regenerate). Without the script: `cp appsettings.dist.json appsettings.json`
  and replace the dummy values.
- `.env` is gitignored too.
- Outside local dev, supply values through environment variables
  (`ConnectionStrings__Default`, `ConnectionStrings__Redis`) or a secret store.

Run tests: `cd backend && dotnet test`

The concurrency tests (many people racing for the last places, reservation expiry racing payment
confirmations) need a real SQL Server, so `dotnet test` skips them. Run them against the Docker
SQL Server with `./scripts/test-concurrency.sh` (or `--all` for every test). Each test creates its
own throwaway database and drops it afterwards; your `EventFlow` database is not touched. CI runs
them in a separate job against its own SQL Server.

End-to-end smoke tests (Playwright) run the main journeys in a real browser against the production
build: sign-up with email verification, an organizer creating and publishing an event, free and
paid booking (test payment gateway), check-in, and an administrator hiding an event. Each test also
fails if the browser blocks anything under the web app's content policy. Run them with
`./scripts/test-e2e.sh` (or `npm run test:e2e` in `frontend`; add `--headed` to watch). They use
their own database, `EventFlowE2E`, rebuilt on every run, and need Docker's SQL Server, Redis and
Mailpit running. CI runs them on every push.

### Frontend

React 19 + TypeScript + Vite, MUI v7, TanStack Router (file-based routes in `src/routes`) and
TanStack Query, axios, react-hook-form + zod. Conventions: `.claude/skills/frontend-dev-guidelines`.

| Command | Does |
|---|---|
| `npm run dev` | Dev server with the API proxy (`VITE_API_PROXY_TARGET` overrides the backend URL) |
| `npm test` | Vitest unit and component tests |
| `npm run lint` / `npm run typecheck` / `npm run format` | ESLint, TypeScript, Prettier |
| `npm run build` | Production build into `dist/` |

`src/routeTree.gen.ts` is generated from `src/routes` by the router plugin and is committed;
commit it whenever you add or rename a route (CI checks this).

### Continuous integration

`.github/workflows/ci.yml` runs on every push to `main` and every pull request, with two jobs:
- **Backend:** restore → `dotnet format --verify-no-changes` → Release build (warnings are errors) →
  unit tests (results + coverage uploaded as artifacts) → vulnerable-package scan.
- **Frontend:** `npm ci` → typecheck → lint → Prettier check → Vitest → build →
  route-tree drift check → `npm audit`.

Run the same checks locally before pushing (from `backend/`):

```bash
dotnet format EventFlow.sln            # fix formatting (CI only verifies)
CI=true dotnet build -c Release        # warnings fail the build, as in CI
dotnet test
../scripts/check-vulnerable-packages.sh
```

Code style lives in `.editorconfig`; shared compiler settings in `backend/Directory.Build.props`.

### Deploying

Production images and a staging deployment live in `backend/Dockerfile`, `frontend/Dockerfile` and
`deploy/`. `./scripts/deploy-staging.sh` builds the images, applies migrations and starts staging at
http://localhost:8088; `./scripts/test-staging.sh` runs the browser suite against it.
`./scripts/db-backup.sh` and `./scripts/db-restore.sh` back up and restore it. The operations
runbook, [docs/runbook.md](docs/runbook.md), covers rollback, production settings, backups and
monitoring.

### Roles and the super administrator

Every account has exactly one role:

| Role | Who | Can |
|---|---|---|
| `User` | everyone who signs up | book, organize events, manage their own account |
| `Admin` | platform staff | the admin area: moderation, lookups, refunds, settings, audit log |
| `SuperAdmin` | the platform's owner | everything an admin can, plus make accounts admins or regular users |

**The first super administrator is seeded from configuration** (`SuperAdmin:Email`, `Name`,
`Password`). `scripts/dev-setup.sh` generates the password into the gitignored
`appsettings.json` and prints it once. The seeder runs when the API starts and is safe to repeat.
It also gives any account without a role the `User` role. It never uses a `CHANGE_ME` password,
and it never changes the password of an account that already exists. To run it on its own, for
example after migrating in a deployment:

```bash
cd backend
dotnet run --project src/EventFlow.Api -- seed
```

In the web app, a super administrator changes roles under **Administration → Accounts**, with a
reason that is audited. `SuperAdmin` itself is only given by the seeder or by someone with server
access:

```bash
dotnet run --project src/EventFlow.Api -- set-role someone@example.com Admin   # User | Admin | SuperAdmin
dotnet run --project src/EventFlow.Api -- grant-admin someone@example.com
dotnet run --project src/EventFlow.Api -- revoke-admin someone@example.com
```

Admin access is checked against the database on every admin request, so removing a role or
suspending an account works at once. The web app shows the new menu after the person's next
sign-in or token refresh (≤ 15 minutes).

### Database migrations

Migrations live in `backend/src/EventFlow.Infrastructure/Persistence/Migrations` and are **never**
applied on startup. `dotnet-ef` is pinned in `backend/.config/dotnet-tools.json` (run `dotnet tool restore`).

```bash
# add a migration (from backend/)
dotnet ef migrations add <Name> -p src/EventFlow.Infrastructure -s src/EventFlow.Api -o Persistence/Migrations
# apply
./scripts/db-migrate.sh
```
