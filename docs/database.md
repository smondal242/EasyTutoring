# Database, multi-tenancy and Row-Level Security

PostgreSQL 15+ (developed on 17). One database (`easytutoring`), one schema (`public`), shared by all centres.
Names are `snake_case` (EFCore.NamingConventions); enums are stored as strings; flexible payloads use `jsonb`.

## Tables
**Global (no tenant column, not RLS-protected):**
| Table | Purpose |
|---|---|
| `tenants` | A centre: name, `slug` (used in URLs), time zone |
| `users` | A person who can sign in (unique email) |
| `memberships` | User ↔ tenant with a role (`Owner`, `Teacher`, `Parent`) |
| `login_tokens` | Hashed single-use sign-in tokens (SHA-256 only, never the raw token) |

**Tenant-owned (all have `tenant_id` and an RLS policy):**
| Table | Purpose |
|---|---|
| `teachers` | Name, bio, photo URL |
| `class_series` | A recurring class: `subject_id`, `year_level` (one year, 0 = Kindergarten to 12; null only on older classes whose title had no year), capacity, price (cents), weekday, start time, duration, date range, `room_id`, status |
| `subjects` | The centre's list of subjects (owner-managed). A class points at one; archived rows stay for history. Unique per centre ignoring case (checked in `SubjectService`). Tenant table with RLS |
| `venues` / `rooms` | Owner-managed places and the rooms in them. A class points at a room; archived rows stay for history. Both are tenant tables with RLS |
| `class_sessions` | Individual dated sessions generated from a series (Scheduled / Cancelled) |
| `students` | Children (first name, year level) |
| `student_guardians` | Links students to parent users |
| `enrolments` | A student's seat in a series (Active / Cancelled); partial unique index prevents duplicate active enrolments |
| `waitlist_entries` | Queue place: Waiting → Offered → Accepted / Expired / Removed, with offer expiry |
| `notifications` | In-app confirmations/alerts per user |
| `domain_events` | Append-only event log (`jsonb` payload) for analytics/automation/AI |

## Roles (why there are two)
| Role | Used by | Notes |
|---|---|---|
| `easytutoring_owner` | Migrator, seed, tests | Owns the tables. Table owners bypass RLS, so the app must NOT use it. Has `CREATEDB` for throwaway test databases (local only) |
| `easytutoring_app` | The API at runtime | Not owner, not superuser, `NOBYPASSRLS`. Gets table privileges via grants in the migration |

Both are created by [`deploy/postgres/create-database.sql`](../deploy/postgres/create-database.sql), which is idempotent and touches nothing else on your server.
In the cloud create the same two roles with strong passwords ([deployment.md](deployment.md)).

## Tenant isolation: three layers
1. **EF Core global query filters** on every tenant entity: `tenant_id == current tenant`.
2. **Postgres RLS**: policy `tenant_isolation` on every tenant table:
   `USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)` (see the `EnableRowLevelSecurity` migration). Safety comes from the app connecting as the non-owner role (table owners bypass RLS).
   `TenantConnectionInterceptor` sets `app.tenant_id` with `set_config` every time a connection opens, so a missing/forgotten filter still cannot leak data.
3. **Write guard:** `SaveChanges` throws if an entity's `tenant_id` differs from the current tenant.

With no tenant set, `easytutoring_app` sees **zero rows** in tenant tables. That is expected, not a bug.
Try it: `psql -U easytutoring_app -d easytutoring -c "select count(*) from students"` returns 0.

A test enumerates all tables with a `tenant_id` column and fails if any lacks RLS, so a new table cannot ship unprotected.

## Migrations
EF Core migrations live in `src/EasyTutoring.Data/Migrations` (`Initial`, `EnableRowLevelSecurity`). Apply them with the Migrator
(`dotnet run --project src/EasyTutoring.Migrator -- --seed`), never from the API. See [development.md](development.md) for creating one.

## Seed data
`Seeder` creates two centres (`sunrise-tutoring`, `bright-minds`), owners, parents, students, teachers, classes and sessions, including one full class.
It is idempotent and only for development (`--seed`).

## Useful queries (as `easytutoring_owner`)
```sql
select slug, name from tenants;
select title, capacity from class_series;
select status, count(*) from waitlist_entries group by status;
-- act like the API for one tenant:
select set_config('app.tenant_id', (select id::text from tenants where slug='sunrise-tutoring'), false);
```
(Owner bypasses RLS, so to see RLS in action connect as `easytutoring_app` and run the `set_config` line first.)

## Backups
Local: `podman exec postgres-17-6 pg_dump -U easytutoring_owner easytutoring > backup.sql`. Cloud: enable the managed server's automated backups and point-in-time restore.
