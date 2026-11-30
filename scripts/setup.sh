#!/usr/bin/env bash
# One-time (and safe to re-run) local setup for macOS / Linux. Works with Podman or Docker.
#
#   ./scripts/setup.sh                                  # uses your Postgres container 'postgres-17-6' if it is running,
#                                                       # otherwise starts the bundled one (easytutoring-postgres)
#   EASYTUTORING_DB_CONTAINER=my-postgres ./scripts/setup.sh   # use a specific running Postgres container
#   SKIP_CREATE_DB=1 ./scripts/setup.sh                 # database/roles already exist (or Postgres is not in a container)
#
# If the script is not executable (a zip download loses the bit):  chmod +x scripts/*.sh   or   bash scripts/setup.sh
set -euo pipefail
cd "$(dirname "$0")/.."

need() { command -v "$1" >/dev/null 2>&1 || { echo "'$1' not found. $2" >&2; exit 1; }; }
need dotnet "Install the .NET 10 SDK (or newer): brew install --cask dotnet-sdk   (or https://dotnet.microsoft.com/download)"
need node   "Install Node.js 22 LTS or newer: brew install node   (or https://nodejs.org)"
need npm    "npm ships with Node.js."

# ---- container engine: prefer Podman, fall back to Docker (Docker Desktop, Colima, OrbStack all work) ----
if command -v podman >/dev/null 2>&1; then ENGINE=podman
elif command -v docker >/dev/null 2>&1; then ENGINE=docker
else echo "Neither podman nor docker found. macOS: brew install podman   (or Docker Desktop / Colima / OrbStack)" >&2; exit 1; fi
echo "==> Using container engine: $ENGINE"

if ! $ENGINE info >/dev/null 2>&1; then
  echo "The container engine is installed but not running." >&2
  if [ "$ENGINE" = podman ]; then
    echo "  Podman on macOS runs in a VM. First time:  podman machine init && podman machine start" >&2
    echo "  Later:                                      podman machine start" >&2
  else
    echo "  Start Docker Desktop (or Colima / OrbStack) and re-run." >&2
  fi
  exit 1
fi

# `podman compose` delegates to docker-compose or podman-compose; make sure one exists.
if ! $ENGINE compose version >/dev/null 2>&1; then
  echo "'$ENGINE compose' is unavailable. macOS: brew install docker-compose   (Podman uses it automatically)" >&2
  exit 1
fi

DB_CONTAINER="${EASYTUTORING_DB_CONTAINER:-postgres-17-6}"
DB_SUPERUSER="${EASYTUTORING_DB_SUPERUSER:-postgres}"

is_running() { $ENGINE ps --format '{{.Names}}' | grep -qx "$1"; }

if [ "${SKIP_CREATE_DB:-0}" != "1" ]; then
  if ! is_running "$DB_CONTAINER"; then
    if [ -n "${EASYTUTORING_DB_CONTAINER:-}" ]; then
      echo "Container '$EASYTUTORING_DB_CONTAINER' is not running (see: $ENGINE ps)." >&2
      exit 1
    fi
    echo "==> No running '$DB_CONTAINER' container: starting the bundled PostgreSQL (easytutoring-postgres, port 5432)"
    $ENGINE compose --profile db up -d postgres
    DB_CONTAINER=easytutoring-postgres
    DB_SUPERUSER=postgres
    printf "    waiting for Postgres"
    READY=0
    # Check over TCP (-h 127.0.0.1): during first-time init Postgres runs a temporary server that only listens on the
    # unix socket, then restarts. A socket-only check would report "ready" too early and the next step would fail.
    for _ in $(seq 1 90); do
      if $ENGINE exec "$DB_CONTAINER" pg_isready -h 127.0.0.1 -U postgres >/dev/null 2>&1; then READY=1; echo " ready"; break; fi
      printf "."; sleep 1
    done
    [ "$READY" = 1 ] || { echo; echo "Postgres did not become ready. See: $ENGINE logs $DB_CONTAINER" >&2; exit 1; }
  fi
  echo "==> Creating database 'easytutoring' inside container '$DB_CONTAINER' (idempotent)"
  $ENGINE exec -i "$DB_CONTAINER" psql -U "$DB_SUPERUSER" -d postgres -v ON_ERROR_STOP=1 < deploy/postgres/create-database.sql \
    || { echo "Could not create the database. Is container '$DB_CONTAINER' running? (try: $ENGINE ps)" >&2; exit 1; }
fi

echo "==> Starting Mailpit (local inbox for sign-in emails; optional)"
$ENGINE compose up -d mailpit || echo "    (Mailpit not started: sign-in still works through the on-screen link in development)"

echo "==> Applying database migrations and seed data"
dotnet run --project src/EasyTutoring.Migrator -- --seed

echo "==> Installing web dependencies"
(cd web && npm ci)

echo
echo "Setup complete. Start the app with:  ./scripts/dev.sh   (or: make dev)"
