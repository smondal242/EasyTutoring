using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Data;

/// <summary>
/// Tenant isolation, defence in depth:
///  1. EF global query filters on every <see cref="TenantEntity"/> (below).
///  2. Postgres Row-Level Security keyed on app.tenant_id (set by <see cref="TenantConnectionInterceptor"/>).
///  3. SaveChanges guard: refuses to write rows belonging to another tenant.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, TenantContext tenant) : DbContext(options)
{
    /// <summary>Referenced by query filters; EF re-evaluates it per context instance.</summary>
    public Guid? CurrentTenantId => tenant.TenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<LoginToken> LoginTokens => Set<LoginToken>();
    public DbSet<PlatformAdmin> PlatformAdmins => Set<PlatformAdmin>();
    public DbSet<PlatformAuditEntry> PlatformAudit => Set<PlatformAuditEntry>();

    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<ClassSeries> ClassSeries => Set<ClassSeries>();
    public DbSet<ClassSession> ClassSessions => Set<ClassSession>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentGuardian> StudentGuardians => Set<StudentGuardian>();
    public DbSet<Enrolment> Enrolments => Set<Enrolment>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Homework> Homework => Set<Homework>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AttachmentBlob> AttachmentBlobs => Set<AttachmentBlob>();
    public DbSet<Curriculum> Curricula => Set<Curriculum>();
    public DbSet<CurriculumTopic> CurriculumTopics => Set<CurriculumTopic>();
    public DbSet<TopicProgress> TopicProgress => Set<TopicProgress>();
    public DbSet<LessonLog> LessonLogs => Set<LessonLog>();
    public DbSet<Attendance> Attendance => Set<Attendance>();
    public DbSet<HomeworkCompletion> HomeworkCompletions => Set<HomeworkCompletion>();
    public DbSet<ProgressNote> ProgressNotes => Set<ProgressNote>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Venue> Venues => Set<Venue>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<AssessmentResult> AssessmentResults => Set<AssessmentResult>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<DomainEvent> DomainEvents => Set<DomainEvent>();

    /// <summary>Tables that carry tenant_id and must have RLS (kept in sync by a test).</summary>
    public static readonly string[] TenantTables =
    [
        "teachers", "class_series", "class_sessions", "students", "student_guardians",
        "enrolments", "waitlist_entries", "notifications", "domain_events", "payments",
        "homework", "attachments", "attachment_blobs", "curricula", "curriculum_topics", "topic_progress", "lesson_logs", "attendance",
        "homework_completions", "progress_notes", "announcements", "assessments", "assessment_results",
        "venues", "rooms", "subjects"
    ];

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<Enum>().HaveConversion<string>();   // readable values for SQL/analytics
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Membership>().HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        b.Entity<LoginToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<PlatformAdmin>().HasKey(x => x.UserId);
        b.Entity<PlatformAuditEntry>().ToTable("platform_audit").HasIndex(x => x.At);

        b.Entity<ClassSeries>().HasIndex(x => new { x.TenantId, x.Status });
        b.Entity<ClassSession>().HasIndex(x => new { x.TenantId, x.StartsAt });
        b.Entity<ClassSession>().HasIndex(x => new { x.TenantId, x.SeriesId });
        b.Entity<StudentGuardian>().HasIndex(x => new { x.TenantId, x.UserId });
        b.Entity<StudentGuardian>().HasIndex(x => new { x.StudentId, x.UserId }).IsUnique();
        b.Entity<Enrolment>().HasIndex(x => new { x.TenantId, x.SeriesId });
        b.Entity<Enrolment>().HasIndex(x => new { x.StudentId, x.SeriesId }).IsUnique().HasFilter("status = 'Active'");
        b.Entity<WaitlistEntry>().HasIndex(x => new { x.TenantId, x.SeriesId, x.Status });
        b.Entity<WaitlistEntry>().HasIndex(x => new { x.StudentId, x.SeriesId }).IsUnique()
            .HasFilter("status IN ('Waiting','Offered')");
        b.Entity<Payment>().HasIndex(x => new { x.TenantId, x.EnrolmentId });
        b.Entity<Teacher>().HasIndex(x => new { x.TenantId, x.UserId }).IsUnique().HasFilter("user_id IS NOT NULL");
        b.Entity<Homework>().ToTable("homework").HasIndex(x => new { x.TenantId, x.SeriesId, x.CreatedAt });
        b.Entity<Attachment>().HasIndex(x => new { x.TenantId, x.HomeworkId });
        b.Entity<Attachment>().HasIndex(x => new { x.TenantId, x.TopicId });
        b.Entity<Attachment>().ToTable(t => t.HasCheckConstraint("ck_attachments_one_owner", "(homework_id IS NULL) <> (topic_id IS NULL)"));
        b.Entity<HomeworkCompletion>().HasIndex(x => new { x.HomeworkId, x.StudentId }).IsUnique();
        b.Entity<ProgressNote>().HasIndex(x => new { x.TenantId, x.SeriesId, x.StudentId, x.CreatedAt });
        b.Entity<Announcement>().HasIndex(x => new { x.TenantId, x.SeriesId, x.CreatedAt });
        b.Entity<Venue>().HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.Entity<Room>().HasIndex(x => new { x.VenueId, x.Name }).IsUnique();
        b.Entity<Room>().HasIndex(x => x.TenantId);
        b.Entity<Subject>().HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        b.Entity<ClassSeries>().HasIndex(x => x.SubjectId);
        b.Entity<ClassSeries>().ToTable(t => t.HasCheckConstraint("ck_class_series_year_level", "year_level IS NULL OR (year_level >= 0 AND year_level <= 12)"));
        b.Entity<Assessment>().HasIndex(x => new { x.TenantId, x.SeriesId, x.Date });
        b.Entity<AssessmentResult>().HasIndex(x => new { x.AssessmentId, x.StudentId }).IsUnique();
        b.Entity<AssessmentResult>().HasIndex(x => new { x.TenantId, x.StudentId });
        b.Entity<AttachmentBlob>().ToTable("attachment_blobs");
        b.Entity<Curriculum>().ToTable("curricula").HasIndex(x => new { x.TenantId, x.TeacherId });
        b.Entity<CurriculumTopic>().HasIndex(x => new { x.TenantId, x.CurriculumId, x.Position });
        b.Entity<TopicProgress>().ToTable("topic_progress").HasIndex(x => new { x.SeriesId, x.TopicId }).IsUnique();
        b.Entity<LessonLog>().HasIndex(x => x.SessionId).IsUnique();
        b.Entity<LessonLog>().HasIndex(x => new { x.TenantId, x.SeriesId });
        b.Entity<Attendance>().ToTable("attendance").HasIndex(x => new { x.SessionId, x.StudentId }).IsUnique();
        b.Entity<Attendance>().HasIndex(x => new { x.TenantId, x.StudentId });
        b.Entity<Notification>().HasIndex(x => new { x.TenantId, x.UserId, x.CreatedAt });
        b.Entity<DomainEvent>().HasIndex(x => new { x.TenantId, x.OccurredAt });
        b.Entity<DomainEvent>().Property(x => x.PayloadJson).HasColumnType("jsonb");

        // Referential integrity (restrict deletes; use status/soft-delete instead of cascading data loss).
        void Fk<TDep, TPrincipal>(System.Linq.Expressions.Expression<Func<TDep, object?>> key)
            where TDep : class where TPrincipal : class
            => b.Entity<TDep>().HasOne<TPrincipal>().WithMany().HasForeignKey(key).OnDelete(DeleteBehavior.Restrict);

        Fk<Membership, Tenant>(x => x.TenantId);
        Fk<Membership, AppUser>(x => x.UserId);
        Fk<LoginToken, AppUser>(x => x.UserId);
        Fk<PlatformAdmin, AppUser>(x => x.UserId);
        Fk<PlatformAuditEntry, AppUser>(x => x.ActorUserId);
        Fk<Teacher, Tenant>(x => x.TenantId);
        Fk<ClassSeries, Tenant>(x => x.TenantId);
        Fk<ClassSeries, Teacher>(x => x.TeacherId);
        Fk<Venue, Tenant>(x => x.TenantId);
        Fk<Room, Tenant>(x => x.TenantId);
        Fk<Room, Venue>(x => x.VenueId);
        Fk<ClassSeries, Room>(x => x.RoomId);
        Fk<Subject, Tenant>(x => x.TenantId);
        Fk<ClassSeries, Subject>(x => x.SubjectId);
        Fk<ClassSession, Tenant>(x => x.TenantId);
        Fk<ClassSession, ClassSeries>(x => x.SeriesId);
        Fk<Student, Tenant>(x => x.TenantId);
        Fk<StudentGuardian, Tenant>(x => x.TenantId);
        Fk<StudentGuardian, Student>(x => x.StudentId);
        Fk<StudentGuardian, AppUser>(x => x.UserId);
        Fk<Enrolment, Tenant>(x => x.TenantId);
        Fk<Enrolment, Student>(x => x.StudentId);
        Fk<Enrolment, ClassSeries>(x => x.SeriesId);
        Fk<WaitlistEntry, Tenant>(x => x.TenantId);
        Fk<WaitlistEntry, Student>(x => x.StudentId);
        Fk<WaitlistEntry, ClassSeries>(x => x.SeriesId);
        Fk<Payment, Tenant>(x => x.TenantId);
        Fk<Payment, Enrolment>(x => x.EnrolmentId);
        Fk<Payment, AppUser>(x => x.RecordedByUserId);
        Fk<Teacher, AppUser>(x => x.UserId);
        Fk<ClassSeries, Curriculum>(x => x.CurriculumId);
        Fk<Homework, Tenant>(x => x.TenantId);
        Fk<Homework, ClassSeries>(x => x.SeriesId);
        Fk<Homework, ClassSession>(x => x.SessionId);
        Fk<Homework, AppUser>(x => x.CreatedByUserId);
        Fk<Attachment, Tenant>(x => x.TenantId);
        Fk<Attachment, Homework>(x => x.HomeworkId);
        Fk<Attachment, AppUser>(x => x.UploadedByUserId);
        Fk<Attachment, CurriculumTopic>(x => x.TopicId);
        Fk<HomeworkCompletion, Tenant>(x => x.TenantId);
        b.Entity<HomeworkCompletion>().HasOne<Homework>().WithMany().HasForeignKey(x => x.HomeworkId).OnDelete(DeleteBehavior.Cascade);
        Fk<HomeworkCompletion, Student>(x => x.StudentId);
        Fk<HomeworkCompletion, AppUser>(x => x.MarkedByUserId);
        Fk<ProgressNote, Tenant>(x => x.TenantId);
        Fk<ProgressNote, Student>(x => x.StudentId);
        Fk<ProgressNote, ClassSeries>(x => x.SeriesId);
        Fk<ProgressNote, AppUser>(x => x.AuthorUserId);
        Fk<Announcement, Tenant>(x => x.TenantId);
        Fk<Announcement, ClassSeries>(x => x.SeriesId);
        Fk<Announcement, AppUser>(x => x.AuthorUserId);
        Fk<Assessment, Tenant>(x => x.TenantId);
        Fk<Assessment, ClassSeries>(x => x.SeriesId);
        Fk<Assessment, AppUser>(x => x.CreatedByUserId);
        Fk<AssessmentResult, Tenant>(x => x.TenantId);
        b.Entity<AssessmentResult>().HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).OnDelete(DeleteBehavior.Cascade);
        Fk<AssessmentResult, Student>(x => x.StudentId);
        Fk<AssessmentResult, AppUser>(x => x.EnteredByUserId);
        Fk<AttachmentBlob, Tenant>(x => x.TenantId);
        b.Entity<AttachmentBlob>().HasOne<Attachment>().WithOne().HasForeignKey<AttachmentBlob>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
        Fk<Curriculum, Tenant>(x => x.TenantId);
        Fk<Curriculum, Teacher>(x => x.TeacherId);
        Fk<CurriculumTopic, Tenant>(x => x.TenantId);
        Fk<CurriculumTopic, Curriculum>(x => x.CurriculumId);
        Fk<TopicProgress, Tenant>(x => x.TenantId);
        Fk<TopicProgress, ClassSeries>(x => x.SeriesId);
        Fk<TopicProgress, ClassSession>(x => x.SessionId);
        b.Entity<TopicProgress>().HasOne<CurriculumTopic>().WithMany().HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade);
        Fk<LessonLog, Tenant>(x => x.TenantId);
        Fk<LessonLog, ClassSession>(x => x.SessionId);
        Fk<LessonLog, ClassSeries>(x => x.SeriesId);
        Fk<LessonLog, AppUser>(x => x.AuthorUserId);
        Fk<Attendance, Tenant>(x => x.TenantId);
        Fk<Attendance, ClassSession>(x => x.SessionId);
        Fk<Attendance, Student>(x => x.StudentId);
        Fk<Notification, Tenant>(x => x.TenantId);
        Fk<Notification, AppUser>(x => x.UserId);
        Fk<DomainEvent, Tenant>(x => x.TenantId);

        TenantFilter<Teacher>(b);
        TenantFilter<Venue>(b);
        TenantFilter<Room>(b);
        TenantFilter<Subject>(b);
        TenantFilter<ClassSeries>(b);
        TenantFilter<ClassSession>(b);
        TenantFilter<Student>(b);
        TenantFilter<StudentGuardian>(b);
        TenantFilter<Enrolment>(b);
        TenantFilter<WaitlistEntry>(b);
        TenantFilter<Payment>(b);
        TenantFilter<Homework>(b);
        TenantFilter<Attachment>(b);
        TenantFilter<AttachmentBlob>(b);
        TenantFilter<Curriculum>(b);
        TenantFilter<CurriculumTopic>(b);
        TenantFilter<TopicProgress>(b);
        TenantFilter<LessonLog>(b);
        TenantFilter<Attendance>(b);
        TenantFilter<HomeworkCompletion>(b);
        TenantFilter<ProgressNote>(b);
        TenantFilter<Announcement>(b);
        TenantFilter<Assessment>(b);
        TenantFilter<AssessmentResult>(b);
        TenantFilter<Notification>(b);
        TenantFilter<DomainEvent>(b);
    }

    private void TenantFilter<T>(ModelBuilder b) where T : TenantEntity
        => b.Entity<T>().HasQueryFilter(e => e.TenantId == CurrentTenantId);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    private void GuardTenant()
    {
        foreach (var entry in ChangeTracker.Entries<TenantEntity>())
        {
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
            {
                entry.Entity.TenantId = tenant.TenantId
                    ?? throw new InvalidOperationException("No tenant in scope; cannot save tenant data.");
            }
            if (tenant.TenantId is { } current && entry.State != EntityState.Unchanged
                && entry.Entity.TenantId != current)
            {
                throw new InvalidOperationException("Cross-tenant write blocked.");
            }
        }
    }
}
