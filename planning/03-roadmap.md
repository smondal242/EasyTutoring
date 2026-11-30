# EasyTutoring – Phased Roadmap

## Phase 0 – Validate (weeks 1–3, minimal code)
- 15 owner interviews, clickable prototype, 3 pilot commitments (see 01 doc §9).
- Decide name/domain, ABN/entity, rough privacy policy approach.
- Output: confirmed top-3 pains and which wedge to lead with.

## Phase 1 – Foundation (weeks 1–4)
- Repo, Docker Compose (Postgres+pgvector, Mailpit, MinIO), CI, lint/test setup
- .NET 10 solution with module layout, EF Core + migrations, OpenAPI -> generated TS client
- Vite React PWA shell, Tailwind + shadcn/ui, responsive layout, dev proxy to API
- Auth (magic link, cookie), tenants, memberships, roles, **EF filters + RLS + Testcontainers isolation tests**
- Append-only `domain_events` + audit log, `IAiService` stub
- Seed data with 2 tenants

## Phase 2 – MVP core (weeks 5–10)  <- sellable to pilots
**Owner:** teachers, programs, terms, class series -> generated sessions, calendar view, capacity, fees (display), student/parent records, CSV import, manual payment status.
**Parent:** magic-link login, kids' enrolments, calendar, cancel/change class, **in-app confirmations**, notification centre.
**System:** capacity-safe enrolment, audit log, email notifications.

## Phase 3 – Waitlist & makeups (weeks 11–14)  <- the differentiator
- Join waitlist, auto-offer on seat release, expiry job, owner override
- Attendance marking, makeup credits, book makeup into spare seats, policies per tenant
- Basic owner analytics (fill rate, waitlist demand, cancellations)

## Phase 4 – Progress & reporting (weeks 15–20)
- Term topic plan (planned vs covered), homework, tests, scores, teacher comments
- Traffic-light trend + parent progress report page (printable/PDF)
- Customisable grading scale & fields per tenant

## Phase 5 – Go live hardening (weeks 21–24)
- Deploy staging/prod (Sydney region), backups + restore drill, monitoring, rate limiting
- Privacy policy, T&Cs, data export/delete, pen-test checklist, load test
- Onboard 3–5 pilot centres; weekly feedback loop

## Phase 6+ – Growth (after paying customers)
Stripe payments + invoices, SMS reminders, public enrolment/trial page, teacher portal, richer analytics, Xero export, calendar sync, multi-location, multi-language, AI progress comments, Capacitor app.

## MVP definition of done
- A new centre can be set up and publish a term timetable in < 30 min.
- A parent can view, cancel, change, and join a waitlist from an iPhone in < 1 min with a clear confirmation.
- No cross-tenant data access (automated test proves it).
- Lighthouse mobile performance >= 90 on key pages.

## Open questions for you
Decided: .NET 10 + PostgreSQL backend, React/Vite PWA, Docker Compose locally, Kubernetes deferred.
1. Cloud: Azure (Australia East) or AWS (ap-southeast-2)? Not needed until staging.
2. Solo, or will others help (changes how strict module boundaries need to be)?
3. Do students ever log in, or parents only (assumed parents only)?
4. Single-location centres only at first (assumed yes)?
5. Do centres charge per term, per class, or monthly? (drives the billing model)
6. Which languages should the UI support early?
7. Timeline/budget to first pilot?

## Suggested next step
Scaffold the project in `EasyTutoring`: Docker Compose, .NET solution with module layout, Vite app, DB schema + migrations, seed data for two tenants, and the first vertical slice (owner creates a class -> parent sees it and enrols with capacity enforced, with a concurrency test).
