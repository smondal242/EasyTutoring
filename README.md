# EasyTutoring

Multi-tenant web app that helps private tutoring and coaching centres manage classes, bookings, waitlists, fees, homework and student progress.
Three roles: **centre owners**, **teachers** and **parents**. Mobile-first, installable as a PWA, cheap to run.

> New here? Pick your machine: **[macOS guide](docs/getting-started-macos.md)** or **[Windows guide](docs/getting-started-windows.md)**.
> Everything is documented in **[docs/](docs/README.md)**.

## What works today
- Passwordless sign-in by emailed single-use link (in development the link is also shown on the sign-in screen).
- **Owner:** add teachers (and invite them to sign in), add, edit and delete classes (weekly sessions generated in Sydney time, DST-safe;
  families are told about changes), see fill rates, waitlist demand and empty-seat value, add families, track fees (paid / pending)
  and send gentle payment reminders.
- **Teacher:** sees only their own classes; roster with student notes; homework with PDFs and a hand-in grid; their own curricula with
  per-class progress and reusable worksheets; a one-minute after-class wrap-up (attendance, topics covered, a note, homework);
  progress check-ins per student; messages to every family in a class.
- **Parent:** see kids' classes, enrol, cancel, join a waitlist, accept a seat offer; per class: homework (and whether it was handed in),
  topics covered, attendance, the teacher's shared notes, check-ins and messages. Every action gives an instant confirmation and an alert.
- Capacity can never be exceeded (row lock per class); freed seats are offered first-in-first-out for 24 hours, then pass on.
- Tenant isolation in three layers: EF query filters, Postgres Row-Level Security, and a write guard.

Not built yet: makeup classes, tests/scores and term reports, online payments (pay the centre directly), SMS.
See [PROGRESS.md](PROGRESS.md) and the [roadmap](planning/03-roadmap.md).

## Quick start

### macOS / Linux
```bash
./scripts/doctor.sh     # optional: checks .NET, Node, container engine, ports
./scripts/setup.sh      # once: Postgres, database + roles, migrations, seed data, web dependencies
./scripts/dev.sh        # API (hot reload) + web dev server
```
Or with make: `make doctor`, `make setup`, `make dev`. Scripts not executable? `chmod +x scripts/*.sh` or run `bash scripts/setup.sh`.

### Windows (PowerShell)
```powershell
.\scripts\setup.ps1
.\scripts\dev.ps1
```

Then open **http://localhost:5173** and sign in as `owner@sunrise.test` (see [seeded accounts](#seeded-accounts)).

`setup` uses your existing Postgres container (`postgres-17-6`, port 5432) if it is running; otherwise it starts a bundled one
(`easytutoring-postgres`) with Podman or Docker. Podman is preferred; Docker works too.

## Seeded accounts
Sign in by email link, no passwords. In development the link is shown on screen (and in Mailpit at http://localhost:8025 if running).

| Centre | Owner | Teachers | Parents |
|---|---|---|---|
| Sunrise Tutoring | `owner@sunrise.test` | `teacher1@sunrise.test` (Ms Chen: Year 5 & 8 Maths), `teacher2@sunrise.test` (Mr Patel: Year 5 English) | `parent1@sunrise.test` (Mia, Leo), `parent2@sunrise.test` (Zoe) |
| Bright Minds Academy | `owner@brightminds.test` | `teacher1@brightminds.test`, `teacher2@brightminds.test` | `parent1@brightminds.test`, `parent2@brightminds.test` |

Teachers see only their own classes: roster (with student notes), homework with PDF attachments, the class curriculum and
progress, and an after-class wrap-up (attendance, topics covered, a note that can be shared with parents, homework).
Teachers also have a homework hand-in grid, per-student progress check-ins (on track / needs attention / excelling, private
unless shared), class-wide messages to families, and reusable PDFs on curriculum topics.
Year 5 Maths comes with a sample curriculum. Parents see homework (and whether it was handed in), progress, the teacher's
check-ins and messages under each child's class.

"Year 5 Maths" has capacity 2 and is already full. Try the waitlist as `parent1@sunrise.test`: join Leo to the waitlist, then cancel Mia's place;
Leo is offered the seat and can accept it.

## Where the database is
PostgreSQL in a container on **localhost:5432**. The app uses its own database inside it and never touches other databases:

| Item | Value |
|---|---|
| Database | `easytutoring` |
| Owner role (migrations, seed) | `easytutoring_owner` / `easytutoring_owner_dev` |
| Runtime role (the API) | `easytutoring_app` / `easytutoring_app_dev` (cannot bypass Row-Level Security) |
| Created by | [`deploy/postgres/create-database.sql`](deploy/postgres/create-database.sql) (idempotent) |

Those passwords are local-development values only. View data with any Postgres client as `easytutoring_owner`
(as `easytutoring_app` you see no rows unless you set `app.tenant_id`; that is tenant isolation working). Details: [docs/database.md](docs/database.md).

## Prerequisites
| Tool | Version | Install (macOS) | Install (Windows) |
|---|---|---|---|
| .NET SDK | 10+ | `brew install --cask dotnet-sdk` | `winget install Microsoft.DotNet.SDK.10` |
| Node.js | 22 LTS+ | `brew install node` | `winget install OpenJS.NodeJS.LTS` |
| Podman or Docker | current | `brew install podman` (then `podman machine init && podman machine start`) | Podman Desktop or Docker Desktop |
| docker-compose | any | `brew install docker-compose` (Podman uses it) | bundled |

Apple Silicon and Intel Macs are both supported (all images are multi-architecture).

## Tests
```bash
dotnet test        # or: make test
```
27 tests (11 unit, 16 API including 12 database tests). Database tests pick a Postgres automatically; see [docs/testing.md](docs/testing.md).

## Layout
```
src/EasyTutoring.Core       entities and pure business rules (no I/O)
src/EasyTutoring.Data       EF Core DbContext, migrations (incl. Row-Level Security), seed
src/EasyTutoring.Api        ASP.NET Core host: auth, tenant filter, endpoints, enrolment/waitlist service
src/EasyTutoring.Migrator   one-shot job that applies migrations (+ optional seed)
web/                        React + TypeScript + Vite + Tailwind PWA
tests/                      xUnit (unit, HTTP, database)
deploy/postgres/            create-database.sql (local DB + roles), init.sql (used by tests)
scripts/                    setup / dev / doctor / reset-db for bash and PowerShell
docs/                       full documentation
planning/                   business case, architecture decisions, roadmap
```

## Documentation
| Topic | File |
|---|---|
| Index of all docs | [docs/README.md](docs/README.md) |
| macOS setup (step by step) | [docs/getting-started-macos.md](docs/getting-started-macos.md) |
| Windows setup | [docs/getting-started-windows.md](docs/getting-started-windows.md) |
| Architecture | [docs/architecture.md](docs/architecture.md) |
| Database, tenancy and RLS | [docs/database.md](docs/database.md) |
| HTTP API reference | [docs/api.md](docs/api.md) |
| Frontend and design system | [docs/frontend.md](docs/frontend.md) |
| Configuration reference | [docs/configuration.md](docs/configuration.md) |
| Developer workflow | [docs/development.md](docs/development.md) |
| Testing | [docs/testing.md](docs/testing.md) |
| Security | [docs/security.md](docs/security.md) |
| Troubleshooting | [docs/troubleshooting.md](docs/troubleshooting.md) |
| Deployment (Azure/AWS/VPS) | [docs/deployment.md](docs/deployment.md) |
| Contributing | [CONTRIBUTING.md](CONTRIBUTING.md) |
| Status snapshot | [PROGRESS.md](PROGRESS.md) |
| Business case, stack, roadmap | [planning/](planning/) |

## Important design rules
- The API connects as **`easytutoring_app`** (not the table owner) so Row-Level Security always applies. Migrations/seed run as **`easytutoring_owner`**.
- Every new tenant-owned table needs a `tenant_id` column, an EF query filter, and an RLS policy migration; a test fails if RLS is missing.
- Money is integer cents; timestamps are UTC; display and scheduling use `Australia/Sydney`.
