using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlatformAdmin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platform_admins",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_admins", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_platform_admins_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "platform_audit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    centre_id = table.Column<Guid>(type: "uuid", nullable: true),
                    detail = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_audit", x => x.id);
                    table.ForeignKey(
                        name: "fk_platform_audit_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_platform_audit_actor_user_id",
                table: "platform_audit",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_platform_audit_at",
                table: "platform_audit",
                column: "at");

            // The ONLY way the platform area sees across centres, and it can only return counts.
            // SECURITY DEFINER: runs as the migrating (table-owner) role, which is not subject to RLS, so the
            // restricted API role can call this function without ever being able to read centre rows itself.
            // A fixed search_path stops a caller from shadowing tables; PUBLIC loses execute, only the app role gets it.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION platform_centre_stats()
RETURNS TABLE (centre_id uuid, teachers bigint, students bigint, families bigint, active_classes bigint, last_activity timestamptz)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = public, pg_temp
AS $$
  SELECT t.id,
    (SELECT count(*) FROM teachers x WHERE x.tenant_id = t.id),
    (SELECT count(*) FROM students x WHERE x.tenant_id = t.id),
    (SELECT count(*) FROM memberships m WHERE m.tenant_id = t.id AND m.role = 'Parent'),
    (SELECT count(*) FROM class_series c WHERE c.tenant_id = t.id AND c.status = 'Active'),
    GREATEST(
      (SELECT max(e.occurred_at) FROM domain_events e WHERE e.tenant_id = t.id),
      (SELECT max(n.created_at) FROM notifications n WHERE n.tenant_id = t.id))
  FROM tenants t
$$;

REVOKE ALL ON FUNCTION platform_centre_stats() FROM PUBLIC;

DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    GRANT EXECUTE ON FUNCTION platform_centre_stats() TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS platform_centre_stats();");

            migrationBuilder.DropTable(
                name: "platform_admins");

            migrationBuilder.DropTable(
                name: "platform_audit");
        }
    }
}
