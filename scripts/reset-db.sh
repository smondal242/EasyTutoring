#!/usr/bin/env bash
# Drops and recreates ONLY the 'easytutoring' database (other databases and the roles are untouched), then re-migrates and re-seeds.
#   ./scripts/reset-db.sh        # asks for confirmation
#   ./scripts/reset-db.sh -y     # no prompt
set -euo pipefail
cd "$(dirname "$0")/.."

if command -v podman >/dev/null 2>&1; then ENGINE=podman; else ENGINE=docker; fi
is_running() { $ENGINE ps --format '{{.Names}}' | grep -qx "$1"; }

DB_CONTAINER="${EASYTUTORING_DB_CONTAINER:-postgres-17-6}"
is_running "$DB_CONTAINER" || DB_CONTAINER=easytutoring-postgres
is_running "$DB_CONTAINER" || { echo "No Postgres container found running (see: $ENGINE ps)" >&2; exit 1; }
SU="${EASYTUTORING_DB_SUPERUSER:-postgres}"

if [ "${1:-}" != "-y" ]; then
  read -r -p "Delete ALL data in database 'easytutoring' in container '$DB_CONTAINER'? [y/N] " a
  [ "$a" = "y" ] || [ "$a" = "Y" ] || { echo "Cancelled."; exit 0; }
fi

$ENGINE exec -i "$DB_CONTAINER" psql -U "$SU" -d postgres -v ON_ERROR_STOP=1 -c "DROP DATABASE IF EXISTS easytutoring WITH (FORCE)"
$ENGINE exec -i "$DB_CONTAINER" psql -U "$SU" -d postgres -v ON_ERROR_STOP=1 < deploy/postgres/create-database.sql
dotnet run --project src/EasyTutoring.Migrator -- --seed
echo "Database reset and re-seeded."
