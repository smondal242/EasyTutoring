# Getting started on macOS

Works on Apple Silicon (M-series) and Intel Macs, macOS 13 or newer. About 15 minutes the first time.
Everything runs locally; nothing is sent anywhere.

## 1. Install the tools (Homebrew)
Install [Homebrew](https://brew.sh) if you do not have it, then:
```bash
brew install --cask dotnet-sdk     # .NET 10 SDK (any 10.x or newer)
brew install node                  # Node.js 22 LTS or newer
brew install podman docker-compose # container engine + the compose tool Podman delegates to
```
Prefer Docker? Install Docker Desktop, Colima or OrbStack instead of Podman. The scripts use Podman if present, otherwise Docker.
(Docker Desktop needs a paid subscription at larger companies; Podman, Colima and OrbStack-for-personal-use do not.)

Check versions: `dotnet --version` (10+), `node --version` (22+).

## 2. Start the container engine
Podman on macOS runs inside a small VM:
```bash
podman machine init       # first time only
podman machine start      # after every reboot
```
Docker Desktop / Colima / OrbStack: just start the app (`colima start`).

## 3. Get the code and check your machine
```bash
cd /path/to/EasyTutoring
chmod +x scripts/*.sh     # only if the executable bit is missing (zip download, or committed from Windows without it)
./scripts/doctor.sh       # read-only check; tells you exactly what is missing
```

## 4. One-time setup
```bash
./scripts/setup.sh        # or: make setup
```
What it does, in order:
1. Detects Podman or Docker and checks it is running.
2. Uses your Postgres container `postgres-17-6` if running; **otherwise starts the bundled Postgres** (`easytutoring-postgres`, port 5432, data kept in a named volume).
3. Creates the `easytutoring` database and two roles inside it ([create-database.sql](../deploy/postgres/create-database.sql); safe to re-run).
4. Starts Mailpit (optional local inbox for sign-in emails).
5. Applies migrations and loads seed data.
6. Runs `npm ci` in `web/`.

Use your own Postgres container: `EASYTUTORING_DB_CONTAINER=my-postgres ./scripts/setup.sh`.
Postgres installed natively (e.g. Postgres.app or `brew install postgresql@17`)? Create the DB with psql and skip step 2-3:
```bash
psql -U postgres -d postgres -v ON_ERROR_STOP=1 -f deploy/postgres/create-database.sql
SKIP_CREATE_DB=1 ./scripts/setup.sh
```

## 5. Run
```bash
./scripts/dev.sh          # or: make dev
```
Open **http://localhost:5173** and sign in as `owner@sunrise.test`. The sign-in link appears on screen in development.
Ctrl+C stops everything.

| URL | What |
|---|---|
| http://localhost:5173 | The app (use this one) |
| http://localhost:5080 | API (also `/health`, `/openapi/v1.json`) |
| http://localhost:8025 | Mailpit inbox |

## 6. Try it on your iPhone
Mac and iPhone on the same Wi-Fi: find the Mac's address with `ipconfig getifaddr en0` and open `http://<that-ip>:5173` in Safari.
Allow the macOS firewall prompt for `node`/`dotnet` the first time. Service workers (offline/PWA install) need HTTPS except on `localhost`;
for a full "Add to Home Screen" test use a tunnel such as `cloudflared tunnel --url http://localhost:5173` or `mkcert`.

## 7. Run the tests
```bash
dotnet test               # or: make test
```
Database tests find Postgres automatically (see [testing.md](testing.md)). With Podman on macOS the Testcontainers path needs the Podman socket;
if you skip that, the tests simply use your local Postgres from step 4:
```bash
# optional: let Testcontainers talk to Podman
export DOCKER_HOST="unix://$(podman machine inspect --format '{{.ConnectionInfo.PodmanSocket.Path}}')"
export TESTCONTAINERS_RYUK_DISABLED=true
```

## macOS specifics worth knowing
- **Port 5000/7000** are taken by AirPlay Receiver on macOS; EasyTutoring deliberately uses **5080** for the API and **5173** for the web app, so there is no clash.
- **Apple Silicon:** `postgres`, `mailpit`, `node` and the .NET images are multi-arch; no emulation or flags needed.
- **Line endings:** `.gitattributes` forces LF, so shell scripts are safe after clone on any OS.
- **Case-insensitive disk:** the default APFS volume is case-insensitive; the code base uses consistent casing so a case-sensitive volume works too.
- **`host.containers.internal`** (Podman) / `host.docker.internal` (Docker) lets containers reach Postgres on the host; only needed for the optional full-container run (`DB_HOST=host.docker.internal` for Docker).
- **Prod-like container run:** `podman compose --profile full up -d --build`, then http://localhost:8088. The first build downloads .NET and Node images.

## Reset or remove
```bash
./scripts/reset-db.sh                      # drop and recreate only the easytutoring database, re-seed
podman compose down                        # stop Mailpit
podman rm -f easytutoring-postgres && podman volume rm easytutoring_easytutoring-pgdata   # remove the bundled Postgres and its data
```

Problems? See [troubleshooting.md](troubleshooting.md).
