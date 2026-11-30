using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <inheritdoc />
    public partial class VenuesAndRooms : Migration
    {
        private static readonly string[] NewTables = ["venues", "rooms"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "room_id",
                table: "class_series",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "venues",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    address = table.Column<string>(type: "text", nullable: true),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venues", x => x.id);
                    table.ForeignKey(
                        name: "fk_venues_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rooms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: true),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rooms", x => x.id);
                    table.ForeignKey(
                        name: "fk_rooms_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_rooms_venues_venue_id",
                        column: x => x.venue_id,
                        principalTable: "venues",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_class_series_room_id",
                table: "class_series",
                column: "room_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_tenant_id",
                table: "rooms",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_rooms_venue_id_name",
                table: "rooms",
                columns: new[] { "venue_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_venues_tenant_id_name",
                table: "venues",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_class_series_rooms_room_id",
                table: "class_series",
                column: "room_id",
                principalTable: "rooms",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Keep what owners already typed: one "Main venue" per centre that has rooms set, one room per distinct name.
            migrationBuilder.Sql(@"
INSERT INTO venues (id, tenant_id, name, archived)
SELECT gen_random_uuid(), t.tenant_id, 'Main venue', false
FROM (SELECT DISTINCT tenant_id FROM class_series WHERE room IS NOT NULL AND btrim(room) <> '') t;

INSERT INTO rooms (id, tenant_id, venue_id, name, archived)
SELECT gen_random_uuid(), r.tenant_id, v.id, r.name, false
FROM (SELECT DISTINCT tenant_id, btrim(room) AS name FROM class_series WHERE room IS NOT NULL AND btrim(room) <> '') r
JOIN venues v ON v.tenant_id = r.tenant_id AND v.name = 'Main venue';

UPDATE class_series c SET room_id = r.id
FROM rooms r
WHERE r.tenant_id = c.tenant_id AND c.room IS NOT NULL AND r.name = btrim(c.room);");

            migrationBuilder.DropColumn(
                name: "room",
                table: "class_series");

            foreach (var t in NewTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {t} " +
                                     "USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
            }
            migrationBuilder.Sql(@"
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON venues, rooms TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var t in NewTables) migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {t};");

            // Put the room names back as text before the rooms table goes.
            migrationBuilder.AddColumn<string>(
                name: "room",
                table: "class_series",
                type: "text",
                nullable: true);
            migrationBuilder.Sql("UPDATE class_series c SET room = r.name FROM rooms r WHERE r.id = c.room_id;");

            migrationBuilder.DropForeignKey(
                name: "fk_class_series_rooms_room_id",
                table: "class_series");

            migrationBuilder.DropTable(
                name: "rooms");

            migrationBuilder.DropTable(
                name: "venues");

            migrationBuilder.DropIndex(
                name: "ix_class_series_room_id",
                table: "class_series");

            migrationBuilder.DropColumn(
                name: "room_id",
                table: "class_series");
        }
    }
}
