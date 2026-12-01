# Architecture

This is the as-built summary. The reasoning and alternatives are in [planning/02-architecture-and-tech-stack.md](../planning/02-architecture-and-tech-stack.md).

## Shape
A modular monolith: one deployable API that also serves the built web app, one PostgreSQL database, no message broker.
Cheap to run and easy to split later.

```
Browser (React PWA) ──same origin──▶ ASP.NET Core API ──▶ PostgreSQL (shared schema, RLS)
                                          │
                                          └─▶ SMTP (Mailpit locally, a real provider in production)
```
- **Development:** Vite serves the web app on :5173 and proxies `/api` to the API on :5080, so cookies and CORS are never an issue.
- **Production:** the API container serves the built web files from `wwwroot` and the API from `/api`; the SPA falls back to `index.html`.

## Projects
| Project | Responsibility | Depends on |
|---|---|---|
| `EasyTutoring.Core` | Entities, enums and pure rules (`SeatRules`, `SessionGenerator`), `TenantContext`. No I/O. | NodaTime |
| `EasyTutoring.Data` | `AppDbContext`, mappings, migrations (incl. RLS), `TenantConnectionInterceptor`, `Seeder` | Core, EF Core, Npgsql |
| `EasyTutoring.Api` | HTTP host: auth, tenant filter, endpoints, `EnrolmentService`, `WaitlistExpiryService`, email | Core, Data |
| `EasyTutoring.Migrator` | One-shot job: apply migrations, optional seed. Runs as the owner role | Data |
| `web/` | React SPA | the HTTP API only |

## Request flow (a tenant call)
1. Cookie auth identifies the user.
2. `TenantEndpointFilter` resolves `{slug}`, requires a membership (otherwise 404), and fills the scoped `TenantContext` (tenant, user, role, time zone).
3. `TenantConnectionInterceptor` runs `set_config('app.tenant_id', …)` on the database connection, which activates the RLS policies.
4. EF global query filters add `tenant_id = …` as well; `SaveChanges` refuses to write rows for another tenant.
5. Endpoint/service runs; the response is JSON.

## Key behaviours
- **Capacity safety:** enrol/accept run in a transaction that takes `SELECT … FOR UPDATE` on the class row. Seats held by unexpired waitlist offers count as taken.
- **Waitlist:** FIFO. Cancelling a seat offers it to the first waiting family for 24 hours; `WaitlistExpiryService` (a `PeriodicTimer`, every 60 s by default) expires stale offers and passes the seat on.
  If you deploy where the app scales to zero, trigger expiry from a scheduled job instead (see [deployment.md](deployment.md)).
- **Scheduling:** weekly sessions are generated with NodaTime in `Australia/Sydney`, so daylight-saving changes keep the wall-clock time.
- **Notifications:** every action writes an in-app notification (the confirmation parents asked for) plus a `domain_events` row (future automation/AI input).
- **Auth:** passwordless magic links (see [security.md](security.md)).
- **Money:** integer cents. **Time:** UTC in storage, local time for display and messages.

## Why these choices (short)
| Decision | Reason |
|---|---|
| .NET 10 + EF Core | Your expertise; fast; strong typing; cheap on small hosts |
| PostgreSQL + RLS | One cheap database for all tenants with a hard isolation wall; `jsonb` and (later) pgvector for AI |
| Shared schema multi-tenancy | Lowest cost and ops; per-tenant schema/DB can come later for big customers |
| React + Vite SPA, PWA | Mobile-friendly, installable, no server-side rendering needed (no public SEO pages yet) |
| Compose now, Kubernetes later | One VM or Container Apps is enough for years; images already run on K8s |

## Extension points
- **AI:** add pgvector in a migration, a service that reads `domain_events`/notes, and endpoints under `/api/centre/{slug}/ai/...`. Keep tenant-scoped access.
- **Payments:** add a `payments` module (Stripe) beside enrolment; fees are already stored in cents.
- **SMS/push:** implement another notifier next to `IEmailSender`.
- **Background work:** move timers into a worker project or scheduled job if load grows.
