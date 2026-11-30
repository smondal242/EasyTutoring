using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyTutoring.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTeaching : Migration
    {
        private static readonly string[] TeachingTables =
        [
            "homework", "attachments", "attachment_blobs", "curricula", "curriculum_topics", "topic_progress", "lesson_logs", "attendance"
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_teachers_tenant_id",
                table: "teachers");

            migrationBuilder.AddColumn<Guid>(
                name: "user_id",
                table: "teachers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "curriculum_id",
                table: "class_series",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "attendance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attendance", x => x.id);
                    table.ForeignKey(
                        name: "fk_attendance_class_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "class_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attendance_students_student_id",
                        column: x => x.student_id,
                        principalTable: "students",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attendance_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "curricula",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    teacher_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    subject = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_curricula", x => x.id);
                    table.ForeignKey(
                        name: "fk_curricula_teachers_teacher_id",
                        column: x => x.teacher_id,
                        principalTable: "teachers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_curricula_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "homework",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "text", nullable: false),
                    instructions = table.Column<string>(type: "text", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_homework", x => x.id);
                    table.ForeignKey(
                        name: "fk_homework_class_series_series_id",
                        column: x => x.series_id,
                        principalTable: "class_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_homework_class_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "class_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_homework_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_homework_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lesson_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    share_note_with_parents = table.Column<bool>(type: "boolean", nullable: false),
                    covered_topic_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    partial_topic_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lesson_logs", x => x.id);
                    table.ForeignKey(
                        name: "fk_lesson_logs_class_series_series_id",
                        column: x => x.series_id,
                        principalTable: "class_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lesson_logs_class_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "class_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lesson_logs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lesson_logs_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "curriculum_topics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    curriculum_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    details = table.Column<string>(type: "text", nullable: true),
                    planned_week = table.Column<int>(type: "integer", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_curriculum_topics", x => x.id);
                    table.ForeignKey(
                        name: "fk_curriculum_topics_curricula_curriculum_id",
                        column: x => x.curriculum_id,
                        principalTable: "curricula",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_curriculum_topics_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    homework_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachments", x => x.id);
                    table.ForeignKey(
                        name: "fk_attachments_homework_homework_id",
                        column: x => x.homework_id,
                        principalTable: "homework",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attachments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attachments_users_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topic_progress",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    series_id = table.Column<Guid>(type: "uuid", nullable: false),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_topic_progress", x => x.id);
                    table.ForeignKey(
                        name: "fk_topic_progress_class_series_series_id",
                        column: x => x.series_id,
                        principalTable: "class_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_topic_progress_class_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "class_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_topic_progress_curriculum_topics_topic_id",
                        column: x => x.topic_id,
                        principalTable: "curriculum_topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_topic_progress_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachment_blobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment_blobs", x => x.id);
                    table.ForeignKey(
                        name: "fk_attachment_blobs_attachments_id",
                        column: x => x.id,
                        principalTable: "attachments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_attachment_blobs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_teachers_tenant_id_user_id",
                table: "teachers",
                columns: new[] { "tenant_id", "user_id" },
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_teachers_user_id",
                table: "teachers",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_class_series_curriculum_id",
                table: "class_series",
                column: "curriculum_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_blobs_tenant_id",
                table: "attachment_blobs",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_homework_id",
                table: "attachments",
                column: "homework_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachments_tenant_id_homework_id",
                table: "attachments",
                columns: new[] { "tenant_id", "homework_id" });

            migrationBuilder.CreateIndex(
                name: "ix_attachments_uploaded_by_user_id",
                table: "attachments",
                column: "uploaded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_attendance_session_id_student_id",
                table: "attendance",
                columns: new[] { "session_id", "student_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_attendance_student_id",
                table: "attendance",
                column: "student_id");

            migrationBuilder.CreateIndex(
                name: "ix_attendance_tenant_id_student_id",
                table: "attendance",
                columns: new[] { "tenant_id", "student_id" });

            migrationBuilder.CreateIndex(
                name: "ix_curricula_teacher_id",
                table: "curricula",
                column: "teacher_id");

            migrationBuilder.CreateIndex(
                name: "ix_curricula_tenant_id_teacher_id",
                table: "curricula",
                columns: new[] { "tenant_id", "teacher_id" });

            migrationBuilder.CreateIndex(
                name: "ix_curriculum_topics_curriculum_id",
                table: "curriculum_topics",
                column: "curriculum_id");

            migrationBuilder.CreateIndex(
                name: "ix_curriculum_topics_tenant_id_curriculum_id_position",
                table: "curriculum_topics",
                columns: new[] { "tenant_id", "curriculum_id", "position" });

            migrationBuilder.CreateIndex(
                name: "ix_homework_created_by_user_id",
                table: "homework",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_homework_series_id",
                table: "homework",
                column: "series_id");

            migrationBuilder.CreateIndex(
                name: "ix_homework_session_id",
                table: "homework",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_homework_tenant_id_series_id_created_at",
                table: "homework",
                columns: new[] { "tenant_id", "series_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lesson_logs_author_user_id",
                table: "lesson_logs",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_lesson_logs_series_id",
                table: "lesson_logs",
                column: "series_id");

            migrationBuilder.CreateIndex(
                name: "ix_lesson_logs_session_id",
                table: "lesson_logs",
                column: "session_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lesson_logs_tenant_id_series_id",
                table: "lesson_logs",
                columns: new[] { "tenant_id", "series_id" });

            migrationBuilder.CreateIndex(
                name: "ix_topic_progress_series_id_topic_id",
                table: "topic_progress",
                columns: new[] { "series_id", "topic_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_topic_progress_session_id",
                table: "topic_progress",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "ix_topic_progress_tenant_id",
                table: "topic_progress",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_topic_progress_topic_id",
                table: "topic_progress",
                column: "topic_id");

            migrationBuilder.AddForeignKey(
                name: "fk_class_series_curricula_curriculum_id",
                table: "class_series",
                column: "curriculum_id",
                principalTable: "curricula",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_teachers_users_user_id",
                table: "teachers",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Tenant isolation for every new table, same policy as the others (see EnableRowLevelSecurity).
            foreach (var t in TeachingTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;");
                migrationBuilder.Sql($"CREATE POLICY tenant_isolation ON {t} " +
                                     "USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
            }
            migrationBuilder.Sql(@"
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'easytutoring_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON homework, attachments, attachment_blobs, curricula, curriculum_topics,
      topic_progress, lesson_logs, attendance TO easytutoring_app;
  END IF;
END
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var t in TeachingTables) migrationBuilder.Sql($"DROP POLICY IF EXISTS tenant_isolation ON {t};");
            migrationBuilder.DropForeignKey(
                name: "fk_class_series_curricula_curriculum_id",
                table: "class_series");

            migrationBuilder.DropForeignKey(
                name: "fk_teachers_users_user_id",
                table: "teachers");

            migrationBuilder.DropTable(
                name: "attachment_blobs");

            migrationBuilder.DropTable(
                name: "attendance");

            migrationBuilder.DropTable(
                name: "lesson_logs");

            migrationBuilder.DropTable(
                name: "topic_progress");

            migrationBuilder.DropTable(
                name: "attachments");

            migrationBuilder.DropTable(
                name: "curriculum_topics");

            migrationBuilder.DropTable(
                name: "homework");

            migrationBuilder.DropTable(
                name: "curricula");

            migrationBuilder.DropIndex(
                name: "ix_teachers_tenant_id_user_id",
                table: "teachers");

            migrationBuilder.DropIndex(
                name: "ix_teachers_user_id",
                table: "teachers");

            migrationBuilder.DropIndex(
                name: "ix_class_series_curriculum_id",
                table: "class_series");

            migrationBuilder.DropColumn(
                name: "user_id",
                table: "teachers");

            migrationBuilder.DropColumn(
                name: "curriculum_id",
                table: "class_series");

            migrationBuilder.CreateIndex(
                name: "ix_teachers_tenant_id",
                table: "teachers",
                column: "tenant_id");
        }
    }
}
