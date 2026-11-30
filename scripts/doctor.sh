#!/usr/bin/env bash
# Preflight check: tells you what is missing before you run setup. Changes nothing.
#   ./scripts/doctor.sh
cd "$(dirname "$0")/.."

ok()   { printf "  [ok]   %s\n" "$1"; }
warn() { printf "  [warn] %s\n" "$1"; WARN=1; }
bad()  { printf "  [FAIL] %s\n" "$1"; FAIL=1; }
WARN=0; FAIL=0

echo "EasyTutoring doctor ($(uname -s) $(uname -m))"

if command -v dotnet >/dev/null 2>&1; then
  v=$(dotnet --version); major=${v%%.*}
  if [ "$major" -ge 10 ] 2>/dev/null; then ok ".NET SDK $v"; else bad ".NET SDK $v is too old (need 10+): brew install --cask dotnet-sdk"; fi
else bad ".NET SDK not found: brew install --cask dotnet-sdk"; fi

if command -v node >/dev/null 2>&1; then
  v=$(node --version | sed 's/^v//'); major=${v%%.*}
  if [ "$major" -ge 22 ] 2>/dev/null; then ok "Node.js $v"; else bad "Node.js $v is too old (need 22+): brew install node"; fi
else bad "Node.js not found: brew install node"; fi

ENGINE=""
if command -v podman >/dev/null 2>&1; then ENGINE=podman
elif command -v docker >/dev/null 2>&1; then ENGINE=docker; fi
if [ -z "$ENGINE" ]; then
  bad "No container engine: brew install podman   (or Docker Desktop / Colima / OrbStack)"
else
  ok "container engine: $ENGINE"
  if $ENGINE info >/dev/null 2>&1; then
    ok "$ENGINE is running"
    if $ENGINE compose version >/dev/null 2>&1; then ok "$ENGINE compose available"; else bad "'$ENGINE compose' missing: brew install docker-compose"; fi
    if $ENGINE ps --format '{{.Names}}' | grep -qx "${EASYTUTORING_DB_CONTAINER:-postgres-17-6}"; then ok "Postgres container '${EASYTUTORING_DB_CONTAINER:-postgres-17-6}' is running"
    elif $ENGINE ps --format '{{.Names}}' | grep -qx easytutoring-postgres; then ok "bundled Postgres (easytutoring-postgres) is running"
    else warn "no Postgres container running; setup will start the bundled one"; fi
  else
    if [ "$ENGINE" = podman ]; then bad "Podman is not running: podman machine init && podman machine start"
    else bad "Docker is not running: start Docker Desktop / Colima / OrbStack"; fi
  fi
fi

port_user() { lsof -nP -iTCP:"$1" -sTCP:LISTEN 2>/dev/null | awk 'NR==2{print $1" (pid "$2")"}'; }
for p in 5080 5173; do
  u=$(port_user $p)
  if [ -n "$u" ]; then warn "port $p is in use by $u (the app needs it)"; else ok "port $p is free"; fi
done
u=$(port_user 5432)
if [ -n "$u" ]; then ok "port 5432 has a listener ($u): Postgres, hopefully"; else warn "nothing on port 5432 yet (setup starts Postgres)"; fi

if [ -d web/node_modules ]; then ok "web dependencies installed"; else warn "web dependencies not installed yet (setup runs npm ci)"; fi

echo
if [ $FAIL -ne 0 ]; then echo "Fix the [FAIL] items, then run ./scripts/setup.sh"; exit 1; fi
[ $WARN -ne 0 ] && echo "Looks workable. Run ./scripts/setup.sh" || echo "All good. Run ./scripts/setup.sh (first time) or ./scripts/dev.sh"
