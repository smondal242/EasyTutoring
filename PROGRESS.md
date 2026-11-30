# Progress snapshot (updated 2026-11-30)

Working notes for whoever picks this up next (human or Claude). Rules and how-tos live in [CLAUDE.md](CLAUDE.md).

## Where things stand
`main` at `e2d9e81` plus **uncommitted venues work** (see below). 67 tests pass (18 unit + 49 API/database). Migrations: `Initial`,
`EnableRowLevelSecurity`, `AddPayments`, `AddTeaching`, `ClassroomTools`, `Assessments`, `VenuesAndRooms`, all applied to the local database. Everything below was checked in a real browser unless marked otherwise.

| Commit | Feature |
|---|---|
| `18f9f7e` | Initial app: multi-tenant classes, enrolment with capacity lock, waitlist with 24 h offers, owner dashboard, parent portal, PWA, docs, macOS readiness (`.gitattributes`, `.gitignore`, setup race fix) |
| `2e38386` | **Edit class** (owner): schedule/dates/teacher/room/fee/capacity; upcoming sessions rebuilt; capacity can't drop below enrolled + offers; extra seats go to the waitlist; **delete class** cancels places and sessions. Families get a `class_updated` / `class_deleted` alert with an optional message |
| `026f3dc` | **Fees** (owner): per-family paid (green) / pending (red, amount) using the class's current fee minus payments; mark paid / undo; gentle reminder (alert + email) listing child, class and amount, max once per 24 h. API project moved under `src` in the `.sln` |
| `b8cc3ea` | **Teacher view, phase 1**: teacher logins (owner invites from Families), teachers see only their classes; roster with student notes; homework with PDF attachments (stored in Postgres behind `IFileStore`); teacher-owned curricula shared across classes with per-class progress; after-class wrap-up (attendance, topics covered/partly, note optionally shared, homework). Parent "Homework & progress" page per child and class |
| `e1e703e` | **Teacher view, phase 2**: homework hand-in grid (done/late/missing; parents see only their child); progress check-ins (on track / needs attention / excelling, private unless shared, history kept); class messages to families; reusable PDFs on curriculum topics. Fixed curriculum editor hiding topic titles |
| `e2d9e81` | **Phase 3, scores and term report**: teachers add tests per class (Tests tab), enter scores, and release them to families (alert without marks; parents see only their own child). Printable **term report** per student and class (attendance %, homework %, topics covered, released scores, shared check-ins), the same view for teacher, owner and parent, with print styles. Links: "Term report" on the roster and on the parent's class page |
| *(uncommitted)* | **Venues and rooms** (owner only): manage venues (name, address) and their rooms (optional capacity) on a Venues page; classes pick a room from the list instead of typing one. A room cannot be used by two classes at overlapping times (the 409 names the class in the way); archive instead of delete once used; changing a class's room alerts families with the venue address. Migration turns existing typed rooms into a "Main venue" per centre, rooms and classes linked (checked on the local data) |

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
1. **AI-drafted report comments** the teacher approves (roadmap Phase 4), plus a teacher-written overall comment on the term report
   (today the report shows shared check-ins). Optional: a score trend chart; a "report for every student" print-all.
2. **Makeup classes**: book an absent student into a spare seat in another session (roadmap Phase 3).
3. Look at the new screens at phone width; add Playwright end-to-end tests for the main flows per role.
4. Generate the TypeScript API client from OpenAPI instead of hand-written types in `web/src/api.ts`.

## Housekeeping
- The old `coaching` database and `coaching_app` / `coaching_owner` roles still exist in the `postgres-17-6` container. Drop when convenient:
  `podman exec postgres-17-6 psql -U postgres -c "DROP DATABASE coaching WITH (FORCE);" -c "DROP ROLE coaching_app;" -c "DROP ROLE coaching_owner;"`
- `nuget.config` uses nuget.org only (the machine-wide config points at an unreachable corporate feed).
- npm only installs versions older than about 3 days on this machine; `web/package-lock.json` pins what resolved.
- Cloud cost figures in `docs/deployment.md` are indicative.
