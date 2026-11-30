-- Used by the integration tests: runs inside a throwaway test database whose owner role is easytutoring_owner.
-- (For your real local database use create-database.sql instead.)
--
-- Two roles on purpose:
--   easytutoring_owner : owns the tables, runs migrations/seed (bypasses Row-Level Security).
--   easytutoring_app   : used by the API at runtime; NOT owner, NOT superuser, NOBYPASSRLS,
--                    so tenant isolation (RLS) is always enforced for application queries.
-- In Azure/AWS, create the same two roles on the managed server (see docs/deployment.md).

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    CREATE ROLE easytutoring_app LOGIN PASSWORD 'easytutoring_app_dev'
      NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
  END IF;
END
$$;

GRANT CONNECT ON DATABASE easytutoring TO easytutoring_app;
GRANT USAGE ON SCHEMA public TO easytutoring_app;

-- pgvector (for future AI features) is intentionally not created here: the standard postgres image does not ship it.
-- Add `CREATE EXTENSION vector;` in a migration when AI features are built and the server has the extension.
