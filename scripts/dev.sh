#!/usr/bin/env bash
# Starts the API (hot reload) and the web dev server together; Ctrl+C stops both.
#   ./scripts/dev.sh
set -euo pipefail
cd "$(dirname "$0")/.."

if command -v podman >/dev/null 2>&1; then ENGINE=podman
elif command -v docker >/dev/null 2>&1; then ENGINE=docker
else ENGINE=""; fi

# Mailpit is optional; never block development if the container engine is stopped.
if [ -n "$ENGINE" ]; then
  $ENGINE compose up -d mailpit >/dev/null 2>&1 || echo "(Mailpit not started; sign-in links also appear on the sign-in screen)"
fi

API_PID=""
cleanup() {
  trap - EXIT INT TERM
  [ -n "$API_PID" ] && kill "$API_PID" 2>/dev/null || true
  # dotnet watch spawns child processes; stop the whole group of this script's children
  pkill -P $$ 2>/dev/null || true
}
trap cleanup EXIT INT TERM

dotnet watch run --non-interactive --project src/EasyTutoring.Api &
API_PID=$!

echo "API:     http://localhost:5080  (OpenAPI: /openapi/v1.json)"
echo "Web:     http://localhost:5173  (open this one)"
echo "Mailpit: http://localhost:8025  (sign-in emails)"
echo "Phone:   http://<this-mac-ip>:5173 on the same Wi-Fi (find it: ipconfig getifaddr en0)"
(cd web && npm run dev)
