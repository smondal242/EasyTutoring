# EasyTutoring (EasyTutoring) – Architecture & Tech Stack

**Status: decided.** .NET 10 backend + PostgreSQL, React/Vite PWA frontend, Docker Compose for local dev. Kubernetes deferred. Cloud provider (Azure vs AWS Sydney) still open.

## 1. Guiding principles
1. **Cheap to run:** one API + one Postgres + static frontend. No microservices, no Redis at the start.
2. **Boring, strongly typed tech** in the owner's strongest skills (.NET, Postgres, Docker).
3. **Local first:** `docker compose up` plus two dev commands works on Mac or Windows.
4. **Mobile-first responsive web + PWA:** same code, no app store.
5. **Multi-tenant from day one** (retrofitting is painful).
6. **Modular monolith:** clear modules so features are added progressively without rewrites.
7. **AI-ready, not AI-first:** structured data and abstractions now; AI features after pilot validation.

## 2. Final stack
| Layer | Choice | Notes |
|---|---|---|
| Backend | **ASP.NET Core, .NET 10 (LTS)**, modular monolith | Minimal APIs or controllers + OpenAPI |
| Database | **PostgreSQL 16+** with **pgvector** extension enabled from day one | Transactions for capacity, RLS for tenancy, JSONB for custom fields |
| ORM | **EF Core + Npgsql**; Dapper for heavy analytics queries | Migrations via EF |
| Internal messaging | Plain handlers or **Wolverine** (avoid MediatR – now commercial) | Domain events between modules |
| Background jobs | **Built-in hosted timer (`WaitlistExpiryService`) today**; Hangfire (Postgres storage) or Quartz.NET when more scheduled work appears | Waitlist offer expiry now; reminders and report refresh later. Safe with several replicas (row lock + state re-check) |
| Auth | Cookie auth; passwordless magic link / OTP for parents, ASP.NET Core Identity or lean custom | Cookies over JWT for a browser app |
| Validation / logs | FluentValidation, Serilog, OpenTelemetry | |
| Frontend | **React + TypeScript on Vite 7**, Tailwind 4 (own small component set; shadcn/ui optional later), TanStack Query + React Router, **vite-plugin-pwa** | SPA behind login; static files. A calendar library (FullCalendar) is deferred; the owner "Today" view is a grouped list |
| API contract | OpenAPI -> generated TS client (Orval or openapi-typescript) | Keeps front/back in sync |
| Email | MailKit or Resend; **Mailpit** locally | SMS later (metered) |
| Files | Deferred (nothing stores files yet). When needed: S3-compatible, MinIO locally, S3/Blob in cloud | Photos, attachments |
| Payments (later) | Stripe (AU) behind `IPaymentProvider` | Start with manual "mark as paid" |
| Tests | xUnit + **Testcontainers** (real Postgres); Playwright (e2e, mobile viewports) | Includes cross-tenant isolation test |
| Observability | OpenTelemetry, Serilog, Sentry (optional), `/health` | Aspire dashboard can be added later |
| Local infra | **Podman (or Docker) Compose** for Mailpit; Postgres is your existing container on localhost:5432 (app gets its own `easytutoring` database) | Identical on Mac/Windows; pgvector deferred (not in the standard image) |

### Decisions made and why
- **Vite SPA, not Next.js:** nearly all screens are behind login (no SEO need); avoids a second Node server beside the .NET API. Public/SEO pages (marketing site, per-centre "book a trial") will be a separate small static or server-rendered site later.
- **Docker Compose, not Aspire (for now):** lowest learning curve, matches production containers. Aspire can be layered on later for the traces dashboard once AI features exist.
- **Kubernetes deferred:** not worth the cost/ops for a pilot (managed control planes ~US$70+/mo before nodes). Keep a Dockerfile per deployable and add a Helm chart when scale or services justify it. Pilot options: single Sydney VPS (Compose or k3s) or a managed container service + managed Postgres.
- **Cloud provider open:** Azure (Australia East) or AWS (ap-southeast-2). Decide before staging deploy; app stays portable.

## 3. Solution layout
**As built (first slice):** a pragmatic layered layout rather than a project per module. Modules are folders/namespaces until the code is big enough to split.
```
EasyTutoring/
  src/
    EasyTutoring.Core/       entities + pure rules (SessionGenerator, SeatRules), tenancy context
    EasyTutoring.Data/       AppDbContext (filters, FKs), RLS migration, seeder, tenant connection interceptor
    EasyTutoring.Api/        host, auth (magic link), tenant endpoint filter, EnrolmentService, endpoints
    EasyTutoring.Migrator/   one-shot migrate/seed job (owner connection)
  web/                             Vite React PWA
  tests/                           xUnit: Core.Tests (unit), Api.Tests (HTTP + Testcontainers)
  deploy/postgres/init.sql         creates the restricted runtime role
  docs/deployment.md, planning/
```
**Target (when it grows):** split into modules (Classes, Enrolments, Waitlist, Makeups, Progress, Billing, Analytics, Notifications), each owning its tables and exposing an interface; modules talk through interfaces or domain events and never reach into each other's tables (enforce with architecture tests such as NetArchTest). Playwright end-to-end tests are still to be added.

## 4. Multi-tenancy strategy
| Model | Pros | Cons |
|---|---|---|
| **Shared DB, shared schema, `tenant_id` + EF global query filter + Postgres RLS (chosen)** | Cheapest, simplest migrations, easy platform metrics | A bug could leak data -> defence in depth + tests |
| Schema per tenant | Better isolation | Migrations across N schemas |
| DB per tenant | Strongest isolation | Expensive and heavy |

Implementation:
- Tenant resolved per request (path `/c/{slug}` locally, subdomain in cloud) and stored in a scoped `ITenantContext`.
- EF **global query filters** add `tenant_id` automatically.
- A DB connection/command **interceptor** runs `SET LOCAL app.tenant_id = ...`; **RLS policies** on every tenant table use `current_setting('app.tenant_id')`. The API's DB role must **not** be a superuser or table owner (otherwise RLS is bypassed).
- Testcontainers test: create two tenants, assert queries and direct SQL as tenant A never return tenant B rows.
- Parents are global `users` with per-tenant `memberships` (a child can attend two centres).

## 5. Roles
`platform_admin` (you), `owner`, `staff/teacher` (schema now, UI later), `parent`. Students are records under guardians, not logins (initially).

## 6. Core domain model (first cut)
```
tenants(id, name, slug, timezone='Australia/Sydney', currency='AUD', settings jsonb)
users(id, email, name, phone)
memberships(id, tenant_id, user_id, role)
students(id, tenant_id, first_name, dob, school_year, notes)
student_guardians(student_id, user_id, relationship)
teachers(id, tenant_id, name, bio, photo_url, user_id?)
programs(id, tenant_id, name, level, description)
terms(id, tenant_id, name, start_date, end_date)
class_series(id, tenant_id, program_id, teacher_id, title, capacity, price_cents, billing_type,
             recurrence (weekday+time / rrule), start_date, end_date, room, status)
class_sessions(id, tenant_id, series_id, starts_at, ends_at, capacity_override, status)   -- generated occurrences
enrolments(id, tenant_id, student_id, series_id, status[active|cancelled|completed], start/end)
session_attendance(id, tenant_id, session_id, student_id, status[present|absent|makeup|late], note)
makeup_credits(id, tenant_id, student_id, source_session_id, expires_at, used_session_id)
makeup_bookings(id, tenant_id, student_id, session_id, credit_id, status)
waitlist_entries(id, tenant_id, series_id, student_id, position, status[waiting|offered|accepted|expired|removed],
                 offered_at, offer_expires_at)
fees/payments(id, tenant_id, enrolment_id, amount_cents, method[cash|bank|card|payid], status, paid_at, reference)
notifications(id, tenant_id, user_id, type, payload, read_at)   -- in-app confirmations
domain_events(id, tenant_id, type, payload jsonb, occurred_at)  -- append-only history (also AI/analytics fuel)
audit_log(id, tenant_id, actor_id, action, entity, entity_id, at, diff)
-- Progress (customisable):
topics(id, tenant_id, series_id, term_id, title, planned_date, status[planned|covered])
assessments(id, tenant_id, series_id, title, type[homework|test|quiz], max_score, due_date)
assessment_results(id, tenant_id, assessment_id, student_id, score, comment)
progress_notes(id, tenant_id, student_id, series_id, author_id, text, created_at)
progress_snapshots(id, tenant_id, student_id, series_id, term_id, trend[improving|steady|needs_attention], computed_at)
custom_fields(id, tenant_id, entity, key, type, config)  -- values as JSONB on the entity
```
Key ideas:
- **Series vs sessions:** owner defines a weekly class for a term; the system generates sessions. One-off changes edit the session only.
- **Money as integer cents**, timestamps UTC (`timestamptz`), display in `Australia/Sydney` (use NodaTime; test DST dates).
- **Soft-delete + audit log** for anything parents/owners can change.
- **Append-only `domain_events`** from day one (outbox pattern) – feeds analytics now and AI later.

## 7. Critical business logic (where bugs hide)
1. **Capacity enforcement:** enrol inside a DB transaction with row locking (`SELECT ... FOR UPDATE`) or an atomic conditional insert. Never trust the UI count. Add a concurrency test (many simultaneous enrolments, assert capacity never exceeded).
2. **Waitlist engine:** seat frees -> next family gets an offer with expiry (e.g. 24h) via email/in-app; accept -> enrol; expiry job -> next in line. FIFO, owner override.
3. **Makeup rules:** configurable per tenant (credit expiry, max per term, same program/level, cancellation notice).
4. **Cancel/change policy:** configurable cut-off; late cancellation = no credit.
5. **Idempotent actions + confirmations:** every parent action writes an in-app notification (+ optional email), a domain event and an audit entry.
6. **Progress trend calc:** transparent rule first (recent score trend + attendance + homework completion); owner can override.

## 8. Performance plan
- Static, cached SPA assets via CDN/reverse proxy; code-split routes; small JS bundle; no heavy state library (TanStack Query for server state).
- Indexes: `(tenant_id, series_id)`, `(tenant_id, starts_at)`, `(tenant_id, student_id)`. Every query tenant-scoped.
- Calendar endpoint returns only the visible date range.
- Analytics via Postgres views/materialised views refreshed by jobs, short-TTL caching.
- Response compression, `AsNoTracking` for reads, compiled queries where hot.
- Realistic load (100s of tenants, 1000s of students) is trivial for one small Postgres; do not scale prematurely.
- Targets: LCP < 2s on a mid-range phone on 4G, API p95 < 200ms.

## 9. UI/UX principles ("exceptionally simple")
- **Parent home = one screen:** next class, kids' cards with traffic-light status, big buttons (*Change*, *Cancel*, *Book makeup*, *Join waitlist*).
- **Owner home = today:** today's classes, fill rate, pending waitlist offers, alerts; everything else two taps away.
- Max 5 top-level nav items per persona; bottom tab bar on mobile.
- Plain language ("Seats left: 2"); confirmation toast plus persistent notification centre.
- Large tap targets, WCAG AA contrast, one-handed use.
- Setup wizards (*Add teacher -> Add class -> Share link*), spreadsheet import with preview, helpful empty states.

## 10. Mobile browser support
- Mobile-first responsive design (Tailwind breakpoints).
- **PWA** via vite-plugin-pwa: manifest, service worker, "Add to Home Screen", offline timetable view. Web push works on Android and iOS 16.4+ (installed PWA only).
- **Same origin:** serve SPA and API behind one reverse proxy (YARP, nginx or Caddy) so cookies work and CORS is unnecessary. Locally use the Vite dev proxy to the API.
- Phone testing on your Wi-Fi: bind Vite and the API to `0.0.0.0`, open `http://<laptop-LAN-IP>:5173`; allow the firewall prompt. For HTTPS (service worker outside localhost) use `mkcert` or a Cloudflare Tunnel/ngrok.
- Test Safari on iPhone specifically; Playwright mobile emulation in CI.
- Later: Capacitor wrapper only if native push/store presence proves necessary.

## 11. Security & privacy (children's data)
- RLS + EF filters; one authorisation layer (policy-based, `can(user, action, resource)`).
- Magic links short-lived and rate-limited; secure `HttpOnly`/`SameSite` cookies; antiforgery for state-changing requests; strict CSP; security headers.
- Encryption in transit and at rest (managed DB); host in a **Sydney region**.
- Data minimisation: first name + year level is enough.
- Consent, privacy policy, per-tenant export/delete, breach-notification plan (Notifiable Data Breaches scheme). Get legal advice before launch.
- Daily backups with a tested restore. Secrets via user-secrets/env/secret manager, never in git.

## 12. AI-readiness (build later, prepare now)
- Use **`Microsoft.Extensions.AI` (`IChatClient`)** behind your own `IAiService`; provider-neutral (Claude, Azure OpenAI, Bedrock).
- **pgvector** in the same Postgres for embeddings (RLS applies).
- AI work runs in background jobs, never in the request path; stream results via SSE when interactive.
- Candidate features: draft progress comments (teacher approves), at-risk flags (rules first), ask-your-data for owners via curated tenant-scoped tools (no free-form text-to-SQL), timetable suggestions from waitlist demand, spreadsheet import column mapping, parent FAQ assistant (RAG over centre policies), message translation.
- Guardrails: tenant context on every call; no-training/minimal-retention provider terms and Sydney-region where possible; send minimal, de-identified data; human approval for parent-facing text; per-tenant feature flag, quota and usage metering; audit which data fed each output; golden-set evals; disclose AI use in the privacy policy.
- Prepare now: `domain_events` history, structured progress data, `IAiService` stub, pgvector enabled.

## 13. Local development setup (Mac or Windows)
Prereqs: .NET 10 SDK, Node.js LTS, Docker Desktop (Windows: WSL2 backend), Git, VS Code / Rider.

`docker-compose.yml` services: `mailpit` (SMTP :1025, UI :8025); profile `full` adds the migrator and API containers (UI on :8088). Postgres is **not** started by Compose: use your existing container on :5432; `deploy/postgres/create-database.sql` creates the `easytutoring` database and the `easytutoring_owner` / `easytutoring_app` roles.

Workflow (scripted by `scripts/setup.ps1|sh` and `scripts/dev.ps1|sh`; see the README):
1. `scripts/setup.*` creates the database in your Postgres container, then starts Mailpit (optional)
2. `dotnet run --project src/EasyTutoring.Migrator -- --seed` (migrations + 2 seeded tenants)
3. `dotnet watch run --project src/EasyTutoring.Api` (API on :5080)
4. `cd web && npm ci && npm run dev` (Vite on :5173, proxying `/api` to the API)

Windows tips: `.gitattributes` with `eol=lf`; keep the repo on a short path; use WSL2 for Docker volumes if file I/O is slow.

## 14. Deployment path (when ready)
| Stage | Option | Approx cost |
|---|---|---|
| Pilot | Single Sydney VPS (Compose or k3s) **or** managed container service (Azure Container Apps / AWS App Runner / Fargate) + managed Postgres | A$30–100/mo |
| Growth | Same, with managed Postgres HA, CDN, separate worker process | A$100–300/mo |
| Scale / multi-service | Kubernetes (AKS/EKS) with Helm, read replicas | as needed |

Containerise from the start (Dockerfile for API, static build served by the proxy or CDN). CI: GitHub Actions (build, test, Testcontainers, Playwright, image push, deploy). Staging + production; EF migrations in the pipeline.

## 15. Pros & cons of this approach
**Pros:** owner's strongest skills; strong typing; real-DB tests with Testcontainers; mature job/ORM tooling; one deployable backend; very low cost; same-origin PWA with no app-store friction; portable (no BaaS lock-in); AI added without re-architecture.
**Cons / watch-outs:**
- Two toolchains (.NET + Node/TypeScript) and no shared validation types; the generated OpenAPI client mitigates this.
- Vite SPA has weak SEO; public pages need a separate small site later.
- Shared-schema tenancy needs discipline (RLS + tests; never connect as superuser).
- Calendar recurrence/timezone/DST logic is deceptively tricky; test with Sydney DST dates.
- iOS PWA push is limited versus native.
- Modular monolith can tangle; enforce boundaries with architecture tests.
- Solo founder owns ops: use managed Postgres and automated backups early.
- AI libraries in .NET change quickly; hide them behind your own interface.

## 16. Extensibility design
- Module-per-feature, internal interfaces, domain events (`EnrolmentCancelled` -> waitlist, notifications, analytics).
- **Feature flags per tenant** (`tenants.settings.features`) for progressive rollout and plan tiers.
- Interfaces for `IPaymentProvider`, `INotifier` (email/SMS/push), `IAiService`.
- JSONB custom fields and per-tenant progress templates (grading scale: marks, grades, rubric).
- Versioned REST API with OpenAPI from the start (native app and integrations later).
- i18n wired in from the start (English first).

## 17. Analytics for owners (MVP -> later)
**MVP:** fill rate per class/time slot, enrolments per term, waitlist length, attendance rate, cancellations and makeups, revenue vs outstanding fees.
**Growth:** demand heatmap (waitlist + fill by day/time/subject), retention/churn by term, teacher utilisation, lifetime value, at-risk students, lead-to-enrolment funnel, revenue forecast, empty-seat opportunity (empty seats x price).
