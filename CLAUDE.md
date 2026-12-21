# EasyTutoring: notes for Claude

Multi-tenant app for private tutoring centres. Three roles per centre: **Owner**, **Teacher**, **Parent**.
.NET 10 minimal API + EF Core + Postgres (Row-Level Security) · React 19 + Vite + Tailwind 4 PWA.
Current state and next steps: [PROGRESS.md](PROGRESS.md). Full docs: [docs/](docs/README.md).

## Rules (from the repo owner)
- **Never add Claude attribution** (no `Co-Authored-By: Claude`, no "Generated with" lines) to commits or PRs.
- Commit as **Subhro Mondal `<smondal242@gmail.com>`** (repo-local git config; the global config is a work identity).
  Check `git log -1 --format=%ae` before pushing. Remote: `github.com/smondal242/EasyTutoring`, branch `main`.
- Commit or push only when asked. The owner usually gives the commit message.
- Plan first when asked for a plan; build in phases; verify in a real browser before saying something works.

## Layout
| Path | What |
|---|---|
| `src/EasyTutoring.Core` | Entities (`Entities/Entities.cs`), rules (`SeatRules`, `SessionGenerator` with NodaTime), `TenantContext` |
| `src/EasyTutoring.Data` | `AppDbContext` (query filters, tenant write guard, `TenantTables` list), migrations, `Seeder` |
| `src/EasyTutoring.Api` | `Program.cs`, `Endpoints/TenantEndpoints.cs` (classes, families, fees…), `Endpoints/TeachingEndpoints.cs` (teacher + parent learning), `Endpoints/PlatformEndpoints.cs` (`/api/platform`), `Platform/PlatformAdminFilter.cs`, `Services/*` |
| `src/EasyTutoring.Migrator` | Applies migrations; `--seed` adds demo data (idempotent, also upgrades old DBs); `--add-platform-admin <email>` |
| `tests/EasyTutoring.Core.Tests` | Pure rule tests |
| `tests/EasyTutoring.Api.Tests` | Service tests against real Postgres via `DbFixture` (`Scope(tenant, user, role)`) |
| `web/src` | `api.ts` (types + fetch helpers), `teaching.tsx` (shared teaching UI), `ui.tsx`, `lib/` (`years.ts`, `classFilters.ts` + vitest tests), `pages/`, `pages/teach/` |

Services: `EnrolmentService` (capacity, waitlist, row lock), `ClassService` (edit/delete class), `FeeService`,
`TeachingService` (+ `TeachingAccess`), `CurriculumService`, `ClassroomService` (hand-in grid, progress, messages), `AssessmentService` (tests/scores, release to families),
`ReportService` (printable term report), `VenueService` (owner-only venues/rooms, room clash rule `Core/Rules/RoomRules.cs`), `SubjectService` (owner-only subject list; year levels and default subjects in `Core/Rules/ClassCatalogRules.cs`), `PlatformService` (create centre + owner, add owner, resend link, counts), `IFileStore`/`DbFileStore`. Report maths lives in `Core/Rules/ReportRules.cs`.

## URLs
- **Browser:** `/{slug}/...` (e.g. `localhost:5173/sunrise-tutoring`), plus `/login` and `/platform`. **API:** `/api/centre/{slug}/...` and `/api/platform/...`.
- Web code gets the centre only through `useSlug()` and `base(slug)` in `web/src/hooks.ts`. To move to subdomains
  (`sunrise.easytutoring.com.au`) change those two and the API's slug lookup (read it from the `Host` header); nothing else.
- `Core/Rules/SlugRules.cs` is the one place that decides what a slug may be (3-40 chars, lowercase letters/digits/single hyphens, not a reserved
  name like `login`/`platform`/`api`). Keep it DNS-label safe. Validate on the server; the web form only suggests.

## Invariants: keep these true
- **Tenant isolation, three layers:** EF query filter, Postgres RLS (`app.tenant_id`), SaveChanges guard.
  Every new table with `tenant_id` must: inherit `TenantEntity`, get `TenantFilter<T>`, be added to `AppDbContext.TenantTables`,
  and get `ENABLE ROW LEVEL SECURITY` + `tenant_isolation` policy + grant to `easytutoring_app` **in its migration**
  (copy the pattern in `*_AddTeaching.cs`). The test `Every_table_with_a_tenant_id_column_has_row_level_security` enforces it.
- The API connects as `easytutoring_app` (no RLS bypass); migrator/seeder/tests' owner context use `easytutoring_owner`.
- **Access rules** (`TeachingAccess`): owner = every class; teacher = classes where `ClassSeries.TeacherId` is their
  `Teacher.UserId` profile; parent = read-only, classes their child is actively enrolled in. A specific item the caller
  can't see → **404**, not 403 (don't reveal it exists); 403 only for whole areas a role never has (e.g. a parent opening the teacher overview). Enforce in services, not just endpoints; owner-only endpoints also use `OwnerOnly(tc)`.
- Teachers see student first name/year/notes and parent **first names only**: never parent emails or fees.
- Scores are private until the teacher releases the test; the term report (`ReportService`) is one parent-safe view for every role
  (released scores + shared check-ins only, no class averages). Don't add private data to it.
- **Platform area (the people who run EasyTutoring) sees counts only.** A platform admin is a row in `platform_admins`, NOT a `Membership` role,
  so they hold no centre membership and every `/api/centre/{slug}` call is a 404 for them. The only cross-centre read is the
  `platform_centre_stats()` SECURITY DEFINER function (centre id + counts + last-activity date); never add a name, email, score or fee to it
  or to `CentreSummary`. The owner's name/email is the one contact detail shown. `PlatformAdminFilter` checks the table on every request and
  requires a sign-in within 8 hours (`auth_time` claim). Every platform write is recorded in `platform_audit` (its column is `centre_id`, not
  `tenant_id`, so the RLS test does not treat it as tenant data). No impersonation / "sign in as owner": don't add one.
- Capacity changes take `SELECT … FOR UPDATE` on `class_series` inside a transaction.
- Files: PDF only (checked by `%PDF-` magic bytes), 10 MB, ≤5 per homework/topic, served `inline` with `nosniff` + CSP.
  A file belongs to exactly one homework **or** topic (check constraint). Uploads use `.DisableAntiforgery()` and rely on the CSRF header.
- CSRF: every non-GET `/api` call must send `X-Requested-With: easytutoring-web` (the web `api()`/`upload()` helpers do).
- **Classes are "Year N Subject":** a class has exactly one year level (`class_series.year_level`, 0 = Kindergarten to 12, required on every save; null only on
  older classes the owner has not edited) and a subject chosen from the centre's own list (`subjects`, owner-managed, never free text). Don't add a
  free-text subject or a year range back. The Classes page filters (year, subject, teacher, days, time window, seats) run in the browser over the full
  list (`web/src/lib/classFilters.ts`); the time window means the whole class fits inside. Curricula still have a free-text `subject`.
- Times: store UTC; centre time zone `Australia/Sydney`; UI formats with `Intl` in that zone. Calendar dates are `DateOnly`.
- Names: use `firstName()` (web) so "Ms Chen" isn't shortened to "Ms".
- Tailwind: merge class strings with `cn()` (tailwind-merge). Plain string concatenation of `inputCls` + `w-24` silently loses `w-24`.

## Run, test, migrate (Windows, this machine)
```powershell
.\scripts\dev.ps1                                          # API (new window, dotnet watch) + web on http://localhost:5173
dotnet test                                                 # 130 tests (57 core + 73 API/db, incl. 1000-user concurrency tests); needs Postgres (see below)
(cd web; npm test)                                          # 18 web unit tests (vitest): class filters, year parsing
dotnet run --project src/EasyTutoring.Migrator -- --seed    # apply migrations + demo data (safe to re-run)
dotnet run --project src/EasyTutoring.Migrator -- --add-platform-admin you@example.com --name "You"   # first platform operator
dotnet ef migrations add <Name> -p src/EasyTutoring.Data -s src/EasyTutoring.Data   # then add RLS to it by hand
```
- Postgres: Podman container **`postgres-17-6`** on 5432, database `easytutoring`. Superuser queries:
  `podman exec postgres-17-6 psql -U postgres -d easytutoring -c "…"` (EF columns are snake_case, e.g. `migration_id`).
- Web build/typecheck: `cd web; npx tsc -b --noEmit` / `npm run build`. **PowerShell blocks `npm.ps1`** (execution policy):
  run npm from Bash, or use `npm.cmd`. The `scripts\*.ps1` may also be blocked; see README for the workaround.
- A running API locks `bin/` DLLs: stop it before `dotnet build`/`dotnet test`.
- Claude's preview servers (`.claude/launch.json`, `autoPort: false`): stopping them leaves `EasyTutoring.Api.exe` and the
  vite `node.exe` running. Wait a few seconds, then check ports 5080/5173 and stop leftovers. Don't kill a server the owner started.
- Mailpit is not available on this laptop (TLS inspection blocks the image pull). Sign-in works through the on-screen dev link; emails log an error.
- Long inline heredoc Python in the Bash tool sometimes fails to parse: write the script to the scratchpad and run it.

## Demo accounts (passwordless; dev link shown on the sign-in page)
| Centre (slug) | Owner | Teachers | Parents |
|---|---|---|---|
| Sunrise Tutoring (`sunrise-tutoring`) | `owner@sunrise.test` | `teacher1@sunrise.test` Ms Chen (Year 5 & 8 Maths), `teacher2@sunrise.test` Mr Patel (Year 5 English) | `parent1@sunrise.test` Priya (Mia, Leo), `parent2@sunrise.test` Sam (Zoe) |
| Bright Minds (`bright-minds`) | `owner@brightminds.test` | `teacher1@` / `teacher2@brightminds.test` | `parent1@` / `parent2@brightminds.test` |
| Platform (`/platform`) | `platform@easytutoring.test` (platform admin, no centre) | | |

When testing the platform area, create a throwaway centre on the `.test` domain, then delete it in SQL afterwards (login_tokens, platform_audit,
memberships, tenants, users, in that order).

The owner's local DB also has families they added themselves (e.g. Meenakshi/Ayush, Subhro/Padu). **Don't modify them** when testing;
use the seeded accounts, and delete any test data afterwards. The seeded term starts ~2 weeks out, so there are no past
lessons: to test a wrap-up, insert a temporary past `class_sessions` row and remove it (and its rows) afterwards.

## Testing conventions
- DB tests are `[SkippableFact]` + `fx.RequireDocker()`; build fresh data per test (new users/classes) because the fixture DB is shared.
- Test access rules from each role's point of view (teacher A vs teacher B, enrolled parent vs stranger parent, owner).
- After UI work, check it in the browser as the relevant roles; the browser pane cannot use file pickers (test uploads via `fetch`).
