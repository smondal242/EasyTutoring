# Configuration reference

ASP.NET Core configuration: `appsettings.json` < `appsettings.{Environment}.json` < environment variables < command line.
In environment variables use double underscores for nesting: `Smtp__Host`, `ConnectionStrings__Default`.
Never commit real secrets; use environment variables or your cloud's secret store.

## API (`src/EasyTutoring.Api`)
| Key | Default (dev) | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | `Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_app;Password=easytutoring_app_dev` | Runtime connection. **Must** use the non-owner `easytutoring_app` role so RLS applies |
| `App:PublicBaseUrl` | `http://localhost:5173` | Base URL placed in sign-in links. In production set your https domain. Empty = derive from the request |
| `Smtp:Host` | `localhost` (Mailpit) | Empty = emails are only logged |
| `Smtp:Port` / `Smtp:UseTls` | `1025` / `false` | Production providers usually 587 + TLS |
| `Smtp:User` / `Smtp:Password` | empty | Credentials if the server needs them |
| `Smtp:From` | `EasyTutoring <no-reply@easytutoring.test>` | Sender; use an address on a domain you have verified with your provider |
| `Waitlist:ExpiryJobEnabled` | `true` | Run the in-process timer that expires seat offers. Set `false` when a scheduled job does it |
| `Waitlist:ExpiryCheckSeconds` | `60` | Timer period |
| `RateLimiting:AuthPerMinute` | `10` | Sign-in requests (`/api/auth/*`, including opening the emailed link) per minute per IP. Keep the default in production; tests and load tests raise it because every in-process client shares one "IP" |
| `RateLimiting:PlatformPerMinute` | `30` | `/api/platform` calls per minute per signed-in operator |
| `ASPNETCORE_ENVIRONMENT` | `Development` locally | `Development` enables on-screen sign-in links, OpenAPI and plain-http cookies. **Never use in production** |
| `ASPNETCORE_URLS` | `http://0.0.0.0:5080` (launchSettings) / `http://+:8080` (container) | Listen address |
| `AllowedHosts` | `*` | Restrict to your domain in production |

## Migrator (`src/EasyTutoring.Migrator`)
| Key | Default | Meaning |
|---|---|---|
| `EASYTUTORING_OWNER_CONNECTION` (or `ConnectionStrings:Owner`) | `Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_owner;Password=easytutoring_owner_dev` | Connection as the owner role |
| `--seed` argument | off | Also load development seed data |

`dotnet ef` design-time tooling also reads `EASYTUTORING_OWNER_CONNECTION`.

## Tests
| Variable | Meaning |
|---|---|
| `EASYTUTORING_TEST_OWNER_CONNECTION` | Use this Postgres (owner role connection string) for database tests ([testing.md](testing.md)) |
| `DOCKER_HOST`, `TESTCONTAINERS_RYUK_DISABLED` | Point Testcontainers at Podman (see [macOS guide](getting-started-macos.md)) |

## Scripts
| Variable | Default | Meaning |
|---|---|---|
| `EASYTUTORING_DB_CONTAINER` | `postgres-17-6` | Existing Postgres container to create the database in; if not running, the bundled one is started |
| `EASYTUTORING_DB_SUPERUSER` | `postgres` | Superuser inside that container |
| `SKIP_CREATE_DB=1` (bash) / `-SkipCreateDb` (PowerShell) | off | Database and roles already exist |
| `DB_HOST` | `host.containers.internal` | Compose only: where containers find the host Postgres (`host.docker.internal` for Docker) |

## Web (`web/`)
| Variable | Meaning |
|---|---|
| `API_URL` | Vite dev proxy target (default `http://localhost:5080`) |

## Ports
| Port | Use |
|---|---|
| 5173 | Web dev server |
| 5080 | API (dev) |
| 5432 | PostgreSQL |
| 8025 / 1025 | Mailpit UI / SMTP |
| 8088 | API container in the prod-like compose run |

## Local development credentials (not secrets)
`easytutoring_owner / easytutoring_owner_dev`, `easytutoring_app / easytutoring_app_dev`, bundled Postgres superuser `postgres / postgres`.
Change all of them for any shared or cloud environment.
