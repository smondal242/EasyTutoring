using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <inheritdoc />
    public partial class ClassroomTools : Migration
    {
        private static readonly string[] NewTables = ["homework_completions", "progress_notes", "announcements"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "homework_id",
                table: "attachments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "topic_id",
                table: "attachments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "announcements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_announcements", x => x.id);
                    table.ForeignKey(
                        name: "fk_announcements_class_series_series_id",
                        column: x => x.series_id,
                        principalTable: "class_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_announcements_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_announcements_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "homework_completions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    homework_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    marked_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    marked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_homework_completions", x => x.id);
                    table.ForeignKey(
                        name: "fk_homework_completions_homework_homework_id",
                        column: x => x.homework_id,
                        principalTable: "homework",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_homework_completions_students_student_id",
                        column: x => x.student_id,
                        principalTable: "students",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_homework_completions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_homework_completions_users_marked_by_user_id",
                        column: x => x.marked_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "progress_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    flag = table.Column<string>(type: "text", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    shared_with_parents = table.Column<bool>(type: "boolean", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_progress_notes", x => x.id);
                    table.ForeignKey(
                        name: "fk_progress_notes_class_series_series_id",
                        column: x => x.series_id,
                        principalTable: "class_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_progress_notes_students_student_id",
                        column: x => x.student_id,
                        principalTable: "students",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_progress_notes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_progress_notes_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_tenant_id_topic_id",
                table: "attachments",
                columns: new[] { "tenant_id", "topic_id" });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_topic_id",
                table: "attachments",
                column: "topic_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachments_one_owner",
                table: "attachments",
                sql: "(homework_id IS NULL) <> (topic_id IS NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_announcements_author_user_id",
                table: "announcements",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_announcements_series_id",
                table: "announcements",
                column: "series_id");

            migrationBuilder.CreateIndex(
                name: "ix_announcements_tenant_id_series_id_created_at",
                table: "announcements",
                columns: new[] { "tenant_id", "series_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_homework_completions_homework_id_student_id",
                table: "homework_completions",
                columns: new[] { "homework_id", "student_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_homework_completions_marked_by_user_id",
                table: "homework_completions",
                column: "marked_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_homework_completions_student_id",
                table: "homework_completions",
                column: "student_id");

            migrationBuilder.CreateIndex(
                name: "ix_homework_completions_tenant_id",
                table: "homework_completions",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_progress_notes_author_user_id",
                table: "progress_notes",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_progress_notes_series_id",
                table: "progress_notes",
                column: "series_id");

            migrationBuilder.CreateIndex(
                name: "ix_progress_notes_student_id",
                table: "progress_notes",
                column: "student_id");

            migrationBuilder.CreateIndex(
                name: "ix_progress_notes_tenant_id_series_id_student_id_created_at",
                table: "progress_notes",
                columns: new[] { "tenant_id", "series_id", "student_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "fk_attachments_curriculum_topics_topic_id",
                table: "attachments",
                column: "topic_id",
                principalTable: "curriculum_topics",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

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
    GRANT SELECT, INSERT, UPDATE, DELETE ON homework_completions, progress_notes, announcements TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var t in NewTables) migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {t};");
            migrationBuilder.DropForeignKey(
                name: "fk_attachments_curriculum_topics_topic_id",
                table: "attachments");

            migrationBuilder.DropTable(
                name: "announcements");

            migrationBuilder.DropTable(
                name: "homework_completions");

            migrationBuilder.DropTable(
                name: "progress_notes");

            migrationBuilder.DropIndex(
                name: "ix_attachments_tenant_id_topic_id",
                table: "attachments");

            migrationBuilder.DropIndex(
                name: "ix_attachments_topic_id",
                table: "attachments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attachments_one_owner",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "topic_id",
                table: "attachments");

            migrationBuilder.AlterColumn<Guid>(
                name: "homework_id",
                table: "attachments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
