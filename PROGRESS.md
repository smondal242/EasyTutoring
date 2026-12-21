# Progress snapshot (updated 2026-11-30)

Working notes for whoever picks this up next (human or Claude). Rules and how-tos live in [CLAUDE.md](CLAUDE.md).

## Where things stand
`main` at `2f5049a`, pushed. 67 tests pass (18 unit + 49 API/database). Migrations: `Initial`,
`EnableRowLevelSecurity`, `AddPayments`, `AddTeaching`, `ClassroomTools`, `Assessments`, `VenuesAndRooms`, all applied to the local database. Everything below was checked in a real browser unless marked otherwise.

| Commit | Feature |
|---|---|
| `18f9f7e` | Initial app: multi-tenant classes, enrolment with capacity lock, waitlist with 24 h offers, owner dashboard, parent portal, PWA, docs, macOS readiness (`.gitattributes`, `.gitignore`, setup race fix) |
| `2e38386` | **Edit class** (owner): schedule/dates/teacher/room/fee/capacity; upcoming sessions rebuilt; capacity can't drop below enrolled + offers; extra seats go to the waitlist; **delete class** cancels places and sessions. Families get a `class_updated` / `class_deleted` alert with an optional message |
| `026f3dc` | **Fees** (owner): per-family paid (green) / pending (red, amount) using the class's current fee minus payments; mark paid / undo; gentle reminder (alert + email) listing child, class and amount, max once per 24 h. API project moved under `src` in the `.sln` |
| `b8cc3ea` | **Teacher view, phase 1**: teacher logins (owner invites from Families), teachers see only their classes; roster with student notes; homework with PDF attachments (stored in Postgres behind `IFileStore`); teacher-owned curricula shared across classes with per-class progress; after-class wrap-up (attendance, topics covered/partly, note optionally shared, homework). Parent "Homework & progress" page per child and class |
| `e1e703e` | **Teacher view, phase 2**: homework hand-in grid (done/late/missing; parents see only their child); progress check-ins (on track / needs attention / excelling, private unless shared, history kept); class messages to families; reusable PDFs on curriculum topics. Fixed curriculum editor hiding topic titles |
| `e2d9e81` | **Phase 3, scores and term report**: teachers add tests per class (Tests tab), enter scores, and release them to families (alert without marks; parents see only their own child). Printable **term report** per student and class (attendance %, homework %, topics covered, released scores, shared check-ins), the same view for teacher, owner and parent, with print styles. Links: "Term report" on the roster and on the parent's class page |
| `2f5049a` | **Venues and rooms** (owner only): manage venues (name, address) and their rooms (optional capacity) on a Venues page; classes pick a room from the list instead of typing one. A room cannot be used by two classes at overlapping times (the 409 names the class in the way); archive instead of delete once used; changing a class's room alerts families with the venue address. Migration turns existing typed rooms into a "Main venue" per centre, rooms and classes linked (checked on the local data) |

## Uncommitted work (2026-12-01): platform area and new URLs
Built and verified in a browser, **not committed yet**. 100 tests pass (38 core + 62 API/db). Migration `PlatformAdmin` is applied to the local DB.
- **URLs:** browser pages are now `/{slug}` (e.g. `localhost:5173/sunrise-tutoring`), API is `/api/centre/{slug}/...` (was `/c/`). Subdomains later
  (`sunrise.easytutoring.com.au`) only need `useSlug()`/`base()` in `web/src/hooks.ts` and the API slug lookup changed. Slug rules: `Core/Rules/SlugRules.cs`.
- **Platform area** (`/platform`, `/api/platform`) for whoever runs EasyTutoring: create a centre + its first owner (emails a sign-in link), add another
  owner, resend the owner link, per-centre counts (teachers, students, families, active classes, last activity), recent-activity audit list.
  **Counts only**: the platform admin is a `platform_admins` row with no centre membership, and the only cross-centre read is the `platform_centre_stats()`
  SECURITY DEFINER function. Sign-in must be within 8 hours. Demo login: `platform@easytutoring.test`. Real one: `Migrator -- --add-platform-admin <email>`.
- Checked in the browser: platform page lists both centres with correct counts, creating a centre works and its owner lands on `/{slug}`, a platform admin
  gets 404 on every `/api/centre/...` call, a centre owner gets 403 on `/api/platform`. Throwaway data was deleted.
- **Not built (on purpose or later):** suspend/reactivate a centre, removing an owner, impersonation (don't add), passkey/TOTP for platform admins, a
  per-centre data export, self-serve centre sign-up, subdomain routing. Platform emails use the same generic sign-in text as everyone else.
- **Before the first real customer (e.g. YoungMinds):** deploy with a real URL, set up a sending domain for emails (SPF/DKIM; emails have never been
  sent for real), backups, then `--add-platform-admin` with a dedicated email.

## Branch `feature/performanceTest` (2026-12-21): concurrency tests, phase 1 of the load plan
Not committed yet. 130 .NET tests pass (57 core + 73 API/db). Details: [docs/testing.md](docs/testing.md#concurrency-and-many-users).
- **New tests:**
  - `ConcurrencyTests`: a 1000-family enrolment storm on a 20-seat class, double clicks on Enrol and Mark paid, and a busy waitlist (cancels, leaves, accepts, walk-ins and the expiry job all at once).
  - `ConcurrentUsersHttpTests`: 1000 users (owners, teachers and parents in two centres, plus platform admins) sign in and use the real API at the same moment. Every response is scanned for other centres' or families' data.
- Checked against deliberate bugs: removing the parent filter, or the class row lock, makes them fail.
- **Code change:** the sign-in and platform rate limits are configurable (`RateLimiting:AuthPerMinute`, `RateLimiting:PlatformPerMinute`). The defaults are unchanged (10 and 30 per minute).
- **What the tests showed:**
  - All rules held: no overbooking, no lost seats, one payment per double click, no data leaks, no 5xx.
  - The first run failed with Postgres "too many clients" when two connection pools were open at once. That is the production risk from the review: two API instances with default pools exceed Postgres' 100 connections. See finding 1 in phase 3 below.
  - Speed on this laptop (in-process, Postgres in a container, 60-connection pool, all 1000 users starting in the same instant): about 535 requests a second. Sign-in p95 is about 1.7 s. The parent `learning` page p50 is about 3.6 s (the per-class queries) and teacher class pages p95 about 7 s. These are not production figures; phase 2 measures properly.
- **Next (from the load plan):**
  - Phase 2: k6 load test against a Production-mode copy, with a `--seed-load` migrator option and pre-written sign-in tokens.
  - Phase 3: fixes. Pool size and Postgres connection limit plus a lock timeout; set the centre once per request; remove the per-class queries in `LearningAsync`; stream PDFs; an email queue; rate-limit by account and IP; persisted cookie keys.

## Class year + subject lists, and class filters (committed in `4ba5e2f`)
At the time: 126 .NET tests (57 core + 69 API/db) and 18 web tests (`cd web; npm test`, vitest) passed. Migration `SubjectsAndYearLevels` is applied to the local DB.
- **One year per class** (`class_series.year_level`: 0 = Kindergarten, 1 to 12) and **subjects from a per-centre list** (`subjects` table, owner page at `/{slug}/subjects`, "Add a subject" shortcut on the class form).
  New centres get the default list the first time the owner opens it; a class can't be saved without a year; archived subjects stay on classes that have them; renaming a subject renames it everywhere.
- **Migration backfill** (checked on a scratch copy of the real DB with awkward rows): free-text subjects folded in case-insensitively, Math/Mathematics become Maths, empty becomes "General"; year read from the
  title ("Year 5 Maths" gives 5, "Yr 7", "Kindergarten"). A title with no year (e.g. "Years 5-6 ...", "Throwaway Delete Test") leaves the year empty: the owner sees a **Set year** badge and the class is never hidden by the year filter until fixed.
- **Classes page filters** (shown once a centre has 6+ classes): search, year, subject, teacher (each dropdown lists only what the other filters leave, with counts), days (+ weekdays/weekends), time window (the whole class must fit inside, presets After school / Evening), seats left.
  State lives in the URL. Parents get "Classes for Mia / Leo" chips that set the year from the child's year text (parsed by `web/src/lib/years.ts`; unreadable years just don't get a chip). Class list is now Monday first. Class form suggests the name ("Year 6 Maths") from year + subject.
- Checked in a browser as owner and parent (desktop and phone width): subjects page, duplicate refused, inline add, auto name, filters from the URL and by clicking, parent chips. Throwaway classes/subjects were deleted afterwards.
- **Not done:** curricula still have a free-text subject; students' year level is still free text (parsed only for the chips); filters run client-side over the full list (move server-side only if a centre reaches thousands of classes); subject/year changes aren't in the platform counts (nothing to add there).

## Not verified yet
- **Venues UI in a browser**: the Venues page, the room picker on the class form and the room line on class cards were typechecked but not seen:
  the Claude window was not showing this session, so the browser pane could not render. The API behaviour was exercised end to end instead
  (owner / teacher / parent sessions, clash, archive and delete rules). Look at them once.
- **Venue edits do not alert families**: renaming a venue or changing its address is silent (only choosing a different room alerts).
- **Phase 3 print output**: the print dialog isn't reachable from Claude's browser pane. Print styles are generated and the screen/phone layouts
  were checked, but look at Print preview / Save as PDF once, in light and dark mode.
- **Phase 3 with real attendance and homework data**: the seeded term has no past lessons, so the report's attendance/homework figures
  are covered by tests but were only seen as "Not marked yet" in the browser.
- **Phone-width layouts** of the teacher pages, Fees, and the parent "Homework & progress" page (built responsive, not looked at).
- **Owner using the teacher pages** (Lessons button on a class card): covered by tests, not clicked through.
- **Emails** (fee reminders, sign-in links, invites): Mailpit can't be pulled on this laptop (corporate TLS inspection), so emails fail
  to send and are logged; the in-app alerts work. Email text is covered by tests.
- **PDF inline viewing** in a normal browser: the headers are correct, but Claude's browser pane has no PDF viewer.
- **macOS**: scripts are syntax-checked and the Windows equivalents run; not yet run on a real Mac.
- **Docker image** (`--profile full`, `Dockerfile`) has never been built.
- `scripts\*.ps1` are blocked by this laptop's PowerShell execution policy (and `npm.ps1` too); steps are run by hand.

## Known limitations and decisions
- Fees use the class's **current** fee (editing a fee changes what existing families owe). No partial-payment UI (the API supports it).
- Waitlist offer expiry runs on an in-process timer; needs a scheduled job if the cloud app scales to zero.
- Absent students do not trigger an alert to parents (deliberately, to avoid noise); attendance is visible on the parent page.
- Deleting a class is a soft delete (status `Archived`); history is kept.
- Files are in Postgres (`attachment_blobs`). Move to S3/Azure Blob by adding another `IFileStore` when volume grows.

## Next steps (suggested)
0. Commit the platform/URL work (owner gives the message), then deploy for the YoungMinds pilot (see "Before the first real customer" above).
1. **AI-drafted report comments** the teacher approves (roadmap Phase 4), plus a teacher-written overall comment on the term report
   (today the report shows shared check-ins). Optional: a score trend chart; a "report for every student" print-all.
2. **Makeup classes**: designed and agreed, not started. See "Makeup classes: agreed design" below. Start at step 1.
3. Look at the new screens at phone width; add Playwright end-to-end tests for the main flows per role.
4. Generate the TypeScript API client from OpenAPI instead of hand-written types in `web/src/api.ts`.

## Makeup classes: agreed design (not built yet)
A makeup is a one-off visit. The student stays enrolled in their home class, so homework, scores, check-ins and the term report all stay with
the home class and home teacher. The makeup teacher only sees the student for that lesson. Decisions made (the defaults), all per-centre settings later:
- **Earning a credit:** needs notice. A parent taps "Can't make it" on an upcoming lesson before a cut-off (default 12 h) and the credit is earned at once.
  A teacher-marked absence without notice earns nothing unless the owner grants one. If the owner cancels a lesson, every enrolled student gets a credit.
- **Expiry:** 8 weeks. **Where:** same subject, future, not cancelled, not the student's own class (owner can override). **Cap per term:** none (setting exists).
- **Spare seats in a lesson** = capacity - enrolled - open waitlist offers - makeup bookings + students who gave notice for that lesson.
  Booking takes the same `SELECT ... FOR UPDATE` on `class_series` as enrolment, so the last spare seat cannot be double-booked. Needs a concurrency test.
- **Cancelling a booking:** before the cut-off the credit returns, after it the credit is lost. **Fees:** unchanged, a makeup is not charged.
- **Access:** teacher sees makeup students only in their own lessons (first name + notes, never parent emails or fees); parent sees only their own
  children's credits and bookings; anything else is a 404. Makeup students get a "makeup" badge on the wrap-up and attendance list.
- **Closing the loop with the home teacher:** (1) the makeup teacher records a short note on what was covered, private by default, shown on the home
  roster card; (2) the missed lesson reads "absent, made up on <date>" on the home roster; (3) a made-up absence does not lower the term report's
  attendance % and the report shows "N lessons made up" (small change to `ReportRules`); (4) when two classes share a curriculum, suggest makeup
  lessons that cover the missed topic first (the missed lesson's topics are in its `LessonLog`).
- **Deliberately left out:** homework from the makeup class for a visitor, and the makeup teacher entering scores. Both would put a student in two
  classes at once and complicate the access rules.
- **Build order:** 1) credits + "Can't make it" + owner grant, new tables with RLS (copy the pattern in `*_Assessments.cs`; add them to
  `AppDbContext.TenantTables`), tests. 2) spare-seat calculation, booking and cancelling with the lock, makeup students on the teacher's attendance
  list, makeup note, report change. 3) per-centre policy settings, credit-expiry job and alerts (reuse the `WaitlistExpiryService` timer; same scale-to-zero
  caveat), analytics. Schema sketch is in `planning/02-architecture-and-tech-stack.md` (`makeup_credits`, `makeup_bookings`).

## Housekeeping
- The old `coaching` database and `coaching_app` / `coaching_owner` roles still exist in the `postgres-17-6` container. Drop when convenient:
  `podman exec postgres-17-6 psql -U postgres -c "DROP DATABASE coaching WITH (FORCE);" -c "DROP ROLE coaching_app;" -c "DROP ROLE coaching_owner;"`
- `nuget.config` uses nuget.org only (the machine-wide config points at an unreachable corporate feed).
- npm only installs versions older than about 3 days on this machine; `web/package-lock.json` pins what resolved.
- Cloud cost figures in `docs/deployment.md` are indicative.
