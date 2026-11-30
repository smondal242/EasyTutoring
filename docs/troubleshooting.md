# Troubleshooting

Start with `./scripts/doctor.sh` (macOS/Linux). It checks tools, container engine, containers and ports without changing anything.

## Setup
| Symptom | Cause and fix |
|---|---|
| `Permission denied: ./scripts/setup.sh` | Executable bit lost (zip download). `chmod +x scripts/*.sh` or `bash scripts/setup.sh` |
| `... is not digitally signed` (Windows) | PowerShell execution policy. See [getting-started-windows.md](getting-started-windows.md#if-powershell-blocks-the-scripts) |
| `The container engine is installed but not running` | Podman: `podman machine start` (after `podman machine init` the first time). Docker: start Docker Desktop / Colima / OrbStack |
| `'podman compose' is unavailable` | `brew install docker-compose` (Podman delegates to it) |
| `port is already allocated` / `address already in use` on 5432 | Another Postgres uses it. Either use that one (`EASYTUTORING_DB_CONTAINER=name ./scripts/setup.sh`) or stop it. Find the owner: `lsof -nP -iTCP:5432 -sTCP:LISTEN` (Mac) / `Get-NetTCPConnection -LocalPort 5432` (Windows) |
| Image pull: `x509: certificate signed by unknown authority` | Corporate TLS inspection. Add your company CA to the Podman VM (or skip Mailpit); see your IT guidance |
| NuGet restore fails / times out | A machine-wide corporate feed is unreachable. The repo `nuget.config` uses nuget.org only; make sure you run commands inside the repo |
| `npm ci` fails with ETARGET / ERESOLVE | Registry release-age policy or stale cache. Use the committed `package-lock.json`; `npm cache clean --force`; retry |
| `dotnet` says SDK 10 not found | Install .NET 10+ (`dotnet --list-sdks`). A newer SDK is fine |
| Migrator: password authentication failed for `easytutoring_owner` | Roles missing or you are talking to a different Postgres on 5432. Re-run setup; check `podman ps` for which container owns the port |

## Running
| Symptom | Fix |
|---|---|
| Sign-in page says "check your email" but nothing arrives | In development the link also shows on screen. For email, start Mailpit (`podman compose up -d mailpit`) and open http://localhost:8025 |
| Everything returns 401 after a restart | Cookie from an older database/user; sign out or clear cookies for `localhost` |
| Seeing no data as `easytutoring_app` in psql | Expected: RLS hides rows without a tenant. Use the owner role, or `select set_config('app.tenant_id','<tenant uuid>',false);` first |
| API 500 on first request, "relation does not exist" | Migrations not applied: `dotnet run --project src/EasyTutoring.Migrator -- --seed` |
| `/api/...` returns the web page | You called an unknown route in production mode; check the path (unknown `/api` routes return JSON 404 in the real app) |
| Phone cannot reach the dev server | Same Wi-Fi? Allow the firewall prompt (macOS: System Settings > Network > Firewall; Windows: allow `node`). Use the LAN IP, not `localhost` |
| PWA will not install on the phone | Needs HTTPS except on localhost. Use `cloudflared tunnel --url http://localhost:5173` or `mkcert` |

## Tests
| Symptom | Fix |
|---|---|
| Database tests are skipped | No Postgres found; run setup, or set `EASYTUTORING_TEST_OWNER_CONNECTION`. The skip message shows why |
| Testcontainers `TypeInitializationException` with Podman | Point `DOCKER_HOST` at the Podman socket and set `TESTCONTAINERS_RYUK_DISABLED=true` ([testing.md](testing.md)), or just use the local Postgres route |
| `permission denied to create database` | `easytutoring_owner` lacks CREATEDB. Re-run `create-database.sql` (it sets it) |

## Containers
| Symptom | Fix |
|---|---|
| `host.containers.internal` not found | Using Docker: `DB_HOST=host.docker.internal podman/docker compose --profile full up` |
| Port 8088 busy | Change the mapping in `docker-compose.yml` |
| Start clean | `podman compose --profile full down`; `./scripts/reset-db.sh` |

## Reset the app database
```bash
./scripts/reset-db.sh        # Windows: .\scripts\reset-db.ps1
```
Only the `easytutoring` database is dropped and re-created; other databases on the server are untouched.

## Still stuck?
Collect: OS and chip, `dotnet --info | head`, `node --version`, `podman --version` (or docker), the failing command and its full output, then open an issue.
