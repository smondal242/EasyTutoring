using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnableRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        // Every table carrying tenant_id. A test (Api.Tests) fails if a tenant_id table lacks RLS.
        private static readonly string[] Tables =
        [
            "teachers", "class_series", "class_sessions", "students", "student_guardians",
            "enrolments", "waitlist_entries", "notifications", "domain_events"
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var t in Tables)
            {
                migrationBuilder.Sql($"ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;");
                // Empty/unset app.tenant_id => NULL => matches no rows (fail closed).
                // Table owner (migrator/seeder) bypasses RLS; the API connects as the restricted role below.
                migrationBuilder.Sql(
                    $"CREATE POLICY tenant_isolation ON {t} " +
                    "USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
            }

            // Grants for the restricted runtime role (created by deploy/postgres/init.sql or by ops).
            migrationBuilder.Sql(@"
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    GRANT USAGE ON SCHEMA public TO easytutoring_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO easytutoring_app;
    ALTER DEFAULT PRIVILEGES IN SCHEMA public
      GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var t in Tables)
            {
                migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {t};");
                migrationBuilder.Sql($"ALTER TABLE {t} DISABLE ROW LEVEL SECURITY;");
            }
        }
    }
}
