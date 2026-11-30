# Testing

```bash
dotnet test
```
27 tests: 11 unit (`tests/EasyTutoring.Core.Tests`) and 16 API tests (`tests/EasyTutoring.Api.Tests`, of which 12 need a database).

## What is covered
| Area | Examples |
|---|---|
| Rules (unit) | Seat maths, FIFO offer order, offer expiry, weekly session generation incl. the April daylight-saving change |
| Tenant isolation (DB) | Every `tenant_id` table has RLS; the runtime role sees nothing without a tenant; cross-tenant reads/writes are blocked |
| Enrolment (DB) | 20 simultaneous enrolments against 3 seats yields exactly 3; cancel → offer → accept; expiry passes the offer on |
| HTTP security | 401 without sign-in, CSRF header required on state-changing calls, unknown `/api` routes return 404 (not the SPA); cross-tenant enrolment is refused (DB test) |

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
