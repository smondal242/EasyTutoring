# Progress snapshot (updated 2026-11-30)

## Rename and macOS readiness (2026-11-30)
- Project renamed to **EasyTutoring** everywhere: solution, projects, namespaces, database `easytutoring`, roles `easytutoring_owner` / `easytutoring_app`,
  env vars `EASYTUTORING_*`, cookie, CSRF header, PWA name. Rebuilt, 27/27 tests pass against the new database on Windows.
  The old `coaching` database and `coaching_*` roles still exist in the Podman Postgres container; drop them when convenient
  (`DROP DATABASE coaching WITH (FORCE); DROP ROLE coaching_app; DROP ROLE coaching_owner;`).
- macOS: setup starts a bundled Postgres when none is running, checks the container engine (Podman machine) and compose, `dev.sh` is robust,
  `doctor.sh`, `reset-db.sh` and a `Makefile` added; npm lockfile verified to contain macOS (arm64/x64) native packages.
  **Not run on a real Mac yet**: scripts were syntax-checked (`bash -n`) and the Windows equivalents were run, so expect to fix small things on first Mac run.
- Documentation expanded: [docs/](docs/README.md) (macOS/Windows guides, architecture, database, API, frontend, configuration, development, testing,
  security, troubleshooting) and CONTRIBUTING.md.
- Leftover: `src/CoachingManagement.Api/` (old folder) could not be removed because Visual Studio locked it; delete it by hand after closing Visual Studio.
  The repo folder itself is still named `CoachingManagement`; rename it when no tool has it open.

## Done and verified on the dev laptop
- Solution builds; 27 of 27 tests pass (11 unit + 16 API tests, including the 12 database tests: tenant isolation via
  Row-Level Security, 20 concurrent enrolments vs capacity 3, waitlist offer/expiry).
- Database `easytutoring` created inside the existing Podman container `postgres-17-6` (localhost:5432), owned by `easytutoring_owner`,
  with the restricted `easytutoring_app` runtime role. Migrations applied and seed data loaded; RLS enabled on all 9 tenant tables.
  Other databases in that container were not touched.
- End-to-end API walkthrough passed against the real DB: sign-in link, owner/parent permissions, other-tenant access blocked (404),
  full class (409), waitlist join, FIFO offer on cancellation, accept offer, confirmations in alerts.
- Web dev server starts and proxies `/api` to the API; production build succeeds.
- Podman-compatible: compose uses fully qualified images and `host.containers.internal`; scripts prefer `podman`, fall back to `docker`.
- Offer deadlines in messages now show Sydney time.

## UI redesign (2026-11-30)
- New design system: Tailwind 4 semantic tokens (light/dark/system, flash-free), Inter variable font, shadcn-style primitives on
  Radix (confirm dialogs), lucide icons, sonner toasts, skeleton loaders, capacity bars, avatars. Responsive: sidebar on desktop,
  top bar + bottom tab bar on phones.
- Checked in a real browser at desktop and phone widths in light and dark: login, parent home, classes, owner dashboard.
- Sign-in emails are now sent in the background, so sign-in responds in about 0.5 s even with no mail server.
- Not yet eyeballed: Add class, Families, Alerts screens, and the confirm dialog (they build and use the same primitives).

## Not verified yet
- Clicking through the UI screens in a browser (API and proxy are verified, the React screens were only built and typechecked).
- `scripts\*.ps1` were not executed: this laptop's PowerShell policy blocks unsigned scripts. The same steps were run by hand. See README for the workaround.
- Mailpit: its image could not be pulled (corporate TLS inspection: `x509: certificate signed by unknown authority`). Optional; sign-in works via the on-screen link.
- The `--profile full` container build (Dockerfile) has not been built.

## Next steps
1. Open http://localhost:5173 and click through both personas (README has accounts and a waitlist exercise).
2. Next features (roadmap Phase 3-4): makeup classes and attendance, progress/homework/tests with traffic-light trend, richer owner analytics.
3. Waitlist expiry works through a built-in timer; add a scheduled job/endpoint if the cloud app scales to zero.
4. Add Playwright end-to-end tests; generate the TS API client from OpenAPI.
5. Commit (nothing is committed yet).

## Notes
- `nuget.config` uses nuget.org only (machine-wide config points at an unreachable corporate feed).
- npm only installs versions older than about 3 days on this machine; `web/package-lock.json` pins what resolved.
- Cloud cost figures in docs/deployment.md are indicative.
