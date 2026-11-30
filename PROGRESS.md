# Progress snapshot (updated 2026-11-30)

Working notes for whoever picks this up next (human or Claude). Rules and how-tos live in [CLAUDE.md](CLAUDE.md).

## Where things stand
`main` at `e1e703e`. 50 tests pass (11 unit + 39 API/database). Migrations: `Initial`, `EnableRowLevelSecurity`, `AddPayments`,
`AddTeaching`, `ClassroomTools`, all applied to the local database. Everything below was checked in a real browser unless marked otherwise.

| Commit | Feature |
|---|---|
| `18f9f7e` | Initial app: multi-tenant classes, enrolment with capacity lock, waitlist with 24 h offers, owner dashboard, parent portal, PWA, docs, macOS readiness (`.gitattributes`, `.gitignore`, setup race fix) |
| `2e38386` | **Edit class** (owner): schedule/dates/teacher/room/fee/capacity; upcoming sessions rebuilt; capacity can't drop below enrolled + offers; extra seats go to the waitlist; **delete class** cancels places and sessions. Families get a `class_updated` / `class_deleted` alert with an optional message |
| `026f3dc` | **Fees** (owner): per-family paid (green) / pending (red, amount) using the class's current fee minus payments; mark paid / undo; gentle reminder (alert + email) listing child, class and amount, max once per 24 h. API project moved under `src` in the `.sln` |
| `b8cc3ea` | **Teacher view, phase 1**: teacher logins (owner invites from Families), teachers see only their classes; roster with student notes; homework with PDF attachments (stored in Postgres behind `IFileStore`); teacher-owned curricula shared across classes with per-class progress; after-class wrap-up (attendance, topics covered/partly, note optionally shared, homework). Parent "Homework & progress" page per child and class |
| `e1e703e` | **Teacher view, phase 2**: homework hand-in grid (done/late/missing; parents see only their child); progress check-ins (on track / needs attention / excelling, private unless shared, history kept); class messages to families; reusable PDFs on curriculum topics. Fixed curriculum editor hiding topic titles |

## Not verified yet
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
1. **Phase 3, progress reporting:** tests/scores per class, a printable term report per student (attendance, homework rate,
   topics covered, latest check-ins), AI-drafted report comments the teacher approves (roadmap Phase 4).
2. **Makeup classes**: book an absent student into a spare seat in another session (roadmap Phase 3).
3. Look at the new screens at phone width; add Playwright end-to-end tests for the main flows per role.
4. Generate the TypeScript API client from OpenAPI instead of hand-written types in `web/src/api.ts`.

## Housekeeping
- The old `coaching` database and `coaching_app` / `coaching_owner` roles still exist in the `postgres-17-6` container. Drop when convenient:
  `podman exec postgres-17-6 psql -U postgres -c "DROP DATABASE coaching WITH (FORCE);" -c "DROP ROLE coaching_app;" -c "DROP ROLE coaching_owner;"`
- `nuget.config` uses nuget.org only (the machine-wide config points at an unreachable corporate feed).
- npm only installs versions older than about 3 days on this machine; `web/package-lock.json` pins what resolved.
- Cloud cost figures in `docs/deployment.md` are indicative.
