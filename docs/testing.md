# Testing

```bash
dotnet test
(cd web; npm test)
```
130 .NET tests: 57 unit (`tests/EasyTutoring.Core.Tests`) and 73 API tests (`tests/EasyTutoring.Api.Tests`, most need a database), plus 18 web unit tests (vitest).

## What is covered
| Area | Examples |
|---|---|
| Rules (unit) | Seat maths, FIFO offer order, offer expiry, weekly session generation incl. the April daylight-saving change |
| Tenant isolation (DB) | Every `tenant_id` table has RLS; the runtime role sees nothing without a tenant; cross-tenant reads/writes are blocked |
| Enrolment (DB) | 20 simultaneous enrolments against 3 seats yields exactly 3; cancel → offer → accept; expiry passes the offer on |
| HTTP security | 401 without sign-in, CSRF header required on state-changing calls, unknown `/api` routes return 404 (not the SPA); cross-tenant enrolment is refused (DB test) |
| Concurrency (DB) | See [Concurrency and many users](#concurrency-and-many-users) |

## Concurrency and many users
These check that the rules still hold when many people act at the same moment. They check correctness, not speed;
real load numbers come from a separate load test against a deployed copy.

| Test | What happens | What must hold |
|---|---|---|
| `ConcurrencyTests.A_storm_of_1000_enrolments_…` | 1000 families enrol in a 20-seat class at once (40 in flight), then the 980 who missed out join the waitlist at once | Exactly 20 enrolled, 980 "full", 980 waiting, no errors |
| `ConcurrencyTests.Double_clicks_…` | Ten "Enrol" clicks for one child, then ten "Mark paid" clicks on that fee | One enrolment, one payment of the full fee, nine polite conflicts each |
| `ConcurrencyTests.A_busy_waitlist_…` | A full class: everyone cancels, three queued families leave, the rest accept offers as they appear, walk-ins try to enrol, the expiry job runs, all at once | Never over capacity; every seat is enrolled or held for the queue; walk-ins always get "full"; nobody is both enrolled and queued |
| `ConcurrentUsersHttpTests.A_thousand_users_at_once_…` | 1000 users (4 owners, 46 teachers and 449 parents in each of two centres, plus 2 platform admins) sign in through `/api/auth/verify` at the same moment and open their usual pages (about 8000 requests through the real API, 60 pooled connections) | No 5xx; nobody sees the other centre's data, another family's child or another teacher's class; the platform area shows no names; out-of-bounds calls are 404/403 |

How the 1000-user test works:
- Users sign in exactly as the emailed link does: the test writes a login token for each user straight into the database, so no email is sent.
- Names carry a per-run marker (`I` + run id + centre letter + S/P/T/C + number), and every response is scanned for markers that should not be there.
- It raises `RateLimiting:AuthPerMinute`, because all in-process clients share one "IP".
- It prints p50/p95/p99 per endpoint. These figures depend on the machine and are not asserted.
- The tests were checked against deliberate bugs. Letting parents see all students made 898 responses fail, and removing the class row lock made the enrolment storm overbook.
- Postgres allows 100 connections by default. The tests cap how many calls run at once, and the 1000-user test clears its connection pool when it finishes. If you add a concurrency test, do the same, or other tests fail with "too many clients".

## Which Postgres do database tests use?
Chosen automatically, in this order:
1. `EASYTUTORING_TEST_OWNER_CONNECTION`, if set (an `easytutoring_owner` connection string).
2. A throwaway container via **Testcontainers** (needs a Docker-compatible API; Docker Desktop works out of the box).
3. Your local Postgres on `localhost:5432` as `easytutoring_owner` (created by setup). The tests create a temporary `easytutoring_test_xxxxxxxx` database and drop it afterwards.

If none is available the database tests are **skipped, not passed**, and the reason is printed.

### Podman
- **Windows:** Testcontainers often cannot use Podman's pipe, so option 3 is used (works after setup).
- **macOS:** to use option 2 with Podman:
  ```bash
  export DOCKER_HOST="unix://$(podman machine inspect --format '{{.ConnectionInfo.PodmanSocket.Path}}')"
  export TESTCONTAINERS_RYUK_DISABLED=true
  dotnet test
  ```
  Otherwise option 3 is used automatically.

## Writing tests
- Rules: plain xUnit in the Core tests; no I/O.
- Database/API: use the shared `DbFixture` (collection fixture) and `WebApplicationFactory<Program>`; seed what you need through `easytutoring_owner`, call through the API as `easytutoring_app`.
- Mark database tests with `[SkippableFact]` and call `fixture.RequireDocker()` first (it skips when no Postgres was found) so machines without Postgres skip rather than fail.
- Concurrency tests should fire real parallel requests and assert the invariant (never more enrolments than seats).

## Manual end-to-end script
Quick API walkthrough with `curl` is in [api.md](api.md#example). UI automation (Playwright) is on the roadmap.
