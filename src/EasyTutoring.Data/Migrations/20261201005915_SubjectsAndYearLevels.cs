using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <summary>
    /// Subjects become a per-centre list (new table, with RLS) and a class picks one by id; a class also gets a single year level.
    /// Existing classes are carried over: free-text subjects are folded into the list (case-insensitive, "Math"/"Mathematics" become
    /// "Maths", same mapping as SubjectRules.Canonical) and the year is read from the title ("Year 5 Maths" gives 5). A title with no
    /// recognisable year leaves the class's year empty for the owner to set.
    /// </summary>
    public partial class SubjectsAndYearLevels : Migration
    {
        private const string CanonicalSubject = @"CASE
            WHEN btrim(subject) = '' THEN 'General'
            WHEN lower(btrim(subject)) IN ('math', 'mathematics', 'mathematic') THEN 'Maths'
            ELSE btrim(subject) END";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "subjects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    archived = table.Column<bool>(type: "boolean", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subjects", x => x.id);
                    table.ForeignKey(
                        name: "fk_subjects_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_subjects_tenant_id_name",
                table: "subjects",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.AddColumn<Guid>(
                name: "subject_id",
                table: "class_series",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "year_level",
                table: "class_series",
                type: "integer",
                nullable: true);

            // Every existing centre starts with the default list, then gains anything else its classes already use.
            migrationBuilder.Sql(@"
INSERT INTO subjects (id, tenant_id, name, archived)
SELECT gen_random_uuid(), t.id, d.name, false
FROM tenants t
CROSS JOIN (VALUES ('Maths'), ('English'), ('Science'), ('Reading'), ('Writing'), ('Coding'), ('Test preparation')) AS d(name);

INSERT INTO subjects (id, tenant_id, name, archived)
SELECT gen_random_uuid(), x.tenant_id, min(x.name), false
FROM (SELECT tenant_id, " + CanonicalSubject + @" AS name FROM class_series) x
WHERE NOT EXISTS (SELECT 1 FROM subjects s WHERE s.tenant_id = x.tenant_id AND lower(s.name) = lower(x.name))
GROUP BY x.tenant_id, lower(x.name);

UPDATE class_series c SET subject_id = s.id
FROM subjects s
WHERE s.tenant_id = c.tenant_id
  AND lower(s.name) = lower(" + CanonicalSubject + @");

UPDATE class_series SET year_level = CASE
    WHEN title ~* '\y(kindergarten|kindy|kinder)\y' THEN 0
    ELSE NULLIF(substring(title from '(?i)\y(?:year|yr)\.?\s*(\d{1,2})\y'), '')::int
  END;
UPDATE class_series SET year_level = NULL WHERE year_level > 12;");

            migrationBuilder.Sql("ALTER TABLE class_series ALTER COLUMN subject_id SET NOT NULL;");

            migrationBuilder.DropColumn(
                name: "subject",
                table: "class_series");

            migrationBuilder.CreateIndex(
                name: "ix_class_series_subject_id",
                table: "class_series",
                column: "subject_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_class_series_year_level",
                table: "class_series",
                sql: "year_level IS NULL OR (year_level >= 0 AND year_level <= 12)");

            migrationBuilder.AddForeignKey(
                name: "fk_class_series_subjects_subject_id",
                table: "class_series",
                column: "subject_id",
                principalTable: "subjects",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Row-level security, like every table with a tenant_id.
            migrationBuilder.Sql("ALTER TABLE subjects ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("CREATE POLICY tenant_isolation ON subjects " +
                                 "USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
            migrationBuilder.Sql(@"
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON subjects TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP POLICY IF EXISTS tenant_isolation ON subjects;");

            migrationBuilder.AddColumn<string>(
                name: "subject",
                table: "class_series",
                type: "text",
                nullable: false,
                defaultValue: "");
            migrationBuilder.Sql("UPDATE class_series c SET subject = s.name FROM subjects s WHERE s.id = c.subject_id;");

            migrationBuilder.DropForeignKey(
                name: "fk_class_series_subjects_subject_id",
                table: "class_series");

            migrationBuilder.DropTable(
                name: "subjects");

            migrationBuilder.DropIndex(
                name: "ix_class_series_subject_id",
                table: "class_series");

            migrationBuilder.DropCheckConstraint(
                name: "ck_class_series_year_level",
                table: "class_series");

            migrationBuilder.DropColumn(
                name: "subject_id",
                table: "class_series");

            migrationBuilder.DropColumn(
                name: "year_level",
                table: "class_series");
        }
    }
}
