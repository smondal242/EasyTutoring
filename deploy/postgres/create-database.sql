-- Creates the application database and its two roles on an EXISTING PostgreSQL server (e.g. your Podman container).
-- Safe to re-run (idempotent). Touches nothing except the 'easytutoring' database and the two easytutoring_* roles.
--
-- Run as a superuser connected to the maintenance database:
--   Get-Content deploy/postgres/create-database.sql | podman exec -i <container> psql -U postgres -d postgres -v ON_ERROR_STOP=1
-- (scripts/setup.ps1 and scripts/setup.sh do this for you)
--
-- Two roles on purpose:
--   easytutoring_owner : owns the database/tables, runs migrations + seed (bypasses Row-Level Security as table owner).
--   easytutoring_app   : used by the API at runtime; NOT owner, NOT superuser, NOBYPASSRLS, so tenant isolation always applies.
-- Passwords here are LOCAL DEVELOPMENT values. Roles are cluster-wide in Postgres, but these two get no access to
-- your other databases (their CONNECT is not granted anywhere else; note PUBLIC may allow connecting to other DBs,
-- yet the roles hold no table privileges there).

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_owner') THEN
    CREATE ROLE easytutoring_owner LOGIN PASSWORD 'easytutoring_owner_dev' NOSUPERUSER CREATEDB NOCREATEROLE;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    CREATE ROLE easytutoring_app LOGIN PASSWORD 'easytutoring_app_dev' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
  END IF;
END
$$;

-- CREATEDB lets the integration tests create/drop throwaway databases without a superuser (local dev only).
ALTER ROLE easytutoring_owner CREATEDB;

-- CREATE DATABASE cannot run inside a DO block; \gexec runs it only when the database is missing.
SELECT 'CREATE DATABASE easytutoring OWNER easytutoring_owner'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'easytutoring')
\gexec

REVOKE ALL ON DATABASE easytutoring FROM PUBLIC;
GRANT CONNECT ON DATABASE easytutoring TO easytutoring_owner, easytutoring_app;

\connect easytutoring
GRANT USAGE ON SCHEMA public TO easytutoring_app;
