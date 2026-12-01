using EasyTutoring.Core.Tenancy;

namespace EasyTutoring.Core.Entities;

/// <summary>Every row of tenant-owned data carries TenantId (EF filter + Postgres RLS enforce isolation).</summary>
public abstract class TenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
}

// ---- Global (not tenant-scoped) tables ----
public class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string TimeZoneId { get; set; } = "Australia/Sydney";
    public string Currency { get; set; } = "AUD";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Membership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Role Role { get; set; }
}

public class LoginToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>
/// A platform operator: someone who runs EasyTutoring itself (not a centre owner). Deliberately NOT a Membership role:
/// they hold no membership in any centre, so every /api/centre/{slug} call is a 404 for them. They see centres only
/// through the counts-only platform_centre_stats() function.
/// </summary>
public class PlatformAdmin
{
    public Guid UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>What a platform admin did, and to which centre. Global table: the column is CentreId, not TenantId, so it
/// is not treated as tenant data (and holds only centre-level facts such as a slug or an owner's email).</summary>
public class PlatformAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ActorUserId { get; set; }
    public string Action { get; set; } = "";
    public Guid? CentreId { get; set; }
    public string? Detail { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}

// ---- Tenant-owned tables ----
public class Teacher : TenantEntity
{
    public string Name { get; set; } = "";
    public string? Bio { get; set; }
    public string? PhotoUrl { get; set; }
    /// <summary>The login linked to this teacher profile (set when the owner invites them to sign in).</summary>
    public Guid? UserId { get; set; }
}

/// <summary>A place the centre teaches at (managed by the owner only). Archived venues keep history but cannot be chosen for new classes.</summary>
public class Venue : TenantEntity
{
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public bool Archived { get; set; }
}

/// <summary>A room at a venue. Classes pick a room, so every class says where it is in the same way.</summary>
public class Room : TenantEntity
{
    public Guid VenueId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>How many students it comfortably fits (optional, used to warn when a class is bigger).</summary>
    public int? Capacity { get; set; }
    public bool Archived { get; set; }
}

/// <summary>A subject the centre teaches (managed by the owner). Classes pick one from the list, so "Maths" is never also "Mathematics".</summary>
public class Subject : TenantEntity
{
    public string Name { get; set; } = "";
    public bool Archived { get; set; }
}

public enum ClassStatus { Active = 1, Archived = 2 }

public class ClassSeries : TenantEntity
{
    public string Title { get; set; } = "";
    /// <summary>What the class teaches, chosen from the centre's subject list.</summary>
    public Guid SubjectId { get; set; }
    /// <summary>The one year level the class teaches (0 = Kindergarten, 1 to 12). Required when saving; null only on classes
    /// that existed before year levels did and whose title had no year in it (the owner sets it when next editing).</summary>
    public int? YearLevel { get; set; }
    public string? Description { get; set; }
    public Guid TeacherId { get; set; }
    public int Capacity { get; set; }
    public int PriceCents { get; set; }
    public string PriceNote { get; set; } = "per term";
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public int DurationMinutes { get; set; } = 60;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    /// <summary>Where the class is held (a room at one of the owner's venues).</summary>
    public Guid? RoomId { get; set; }
    public ClassStatus Status { get; set; } = ClassStatus.Active;
    /// <summary>The curriculum this class follows (owned by a teacher; can be shared by several classes).</summary>
    public Guid? CurriculumId { get; set; }
}

public enum SessionStatus { Scheduled = 1, Cancelled = 2 }

public class ClassSession : TenantEntity
{
    public Guid SeriesId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.Scheduled;
}

public class Student : TenantEntity
{
    public string FirstName { get; set; } = "";
    public string? YearLevel { get; set; }
    public string? Notes { get; set; }
}

public class StudentGuardian : TenantEntity
{
    public Guid StudentId { get; set; }
    public Guid UserId { get; set; }
}

public enum EnrolmentStatus { Active = 1, Cancelled = 2 }

public class Enrolment : TenantEntity
{
    public Guid StudentId { get; set; }
    public Guid SeriesId { get; set; }
    public EnrolmentStatus Status { get; set; } = EnrolmentStatus.Active;
    public DateTimeOffset EnrolledAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CancelledAt { get; set; }
}

/// <summary>
/// Money received for one enrolment (recorded by the owner; families pay the centre directly).
/// Fee owed for an active enrolment = the class fee; outstanding = fee - sum of its payments.
/// </summary>
public class Payment : TenantEntity
{
    public Guid EnrolmentId { get; set; }
    public int AmountCents { get; set; }
    public DateTimeOffset PaidAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? RecordedByUserId { get; set; }
    public string? Note { get; set; }
}

public enum WaitlistStatus { Waiting = 1, Offered = 2, Accepted = 3, Expired = 4, Removed = 5 }

public class WaitlistEntry : TenantEntity
{
    public Guid SeriesId { get; set; }
    public Guid StudentId { get; set; }
    public WaitlistStatus Status { get; set; } = WaitlistStatus.Waiting;
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? OfferedAt { get; set; }
    public DateTimeOffset? OfferExpiresAt { get; set; }
}

public class Notification : TenantEntity
{
    public Guid UserId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
}

// ---- Teaching: homework, files, curriculum, lessons, attendance ----

public class Homework : TenantEntity
{
    public Guid SeriesId { get; set; }
    /// <summary>The lesson it was set in, when set from the after-class wrap-up.</summary>
    public Guid? SessionId { get; set; }
    public string Title { get; set; } = "";
    public string? Instructions { get; set; }
    public DateOnly? DueDate { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

public enum HomeworkStatus { Done = 1, Late = 2, Missing = 3 }

/// <summary>Whether one student handed in one piece of homework.</summary>
public class HomeworkCompletion : TenantEntity
{
    public Guid HomeworkId { get; set; }
    public Guid StudentId { get; set; }
    public HomeworkStatus Status { get; set; }
    public Guid? MarkedByUserId { get; set; }
    public DateTimeOffset MarkedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum ProgressFlag { OnTrack = 1, NeedsAttention = 2, Excelling = 3 }

/// <summary>A teacher's check-in on one student in one class. Kept as history; the latest is the current flag.</summary>
public class ProgressNote : TenantEntity
{
    public Guid StudentId { get; set; }
    public Guid SeriesId { get; set; }
    public ProgressFlag Flag { get; set; }
    public string? Comment { get; set; }
    public bool SharedWithParents { get; set; }
    public Guid? AuthorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A message from the teacher to every family in a class (e.g. "bring a calculator on Thursday").</summary>
public class Announcement : TenantEntity
{
    public Guid SeriesId { get; set; }
    public string Body { get; set; } = "";
    public Guid? AuthorUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// File metadata. Belongs to exactly one of: a homework, or a curriculum topic (a reusable resource such as a worksheet).
/// The bytes live in <see cref="AttachmentBlob"/> (same Id) so listing never loads content.
/// </summary>
public class Attachment : TenantEntity
{
    public Guid? HomeworkId { get; set; }
    public Guid? TopicId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "application/pdf";
    public long SizeBytes { get; set; }
    public Guid? UploadedByUserId { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>File content, stored in Postgres for now (tenant-isolated and backed up with everything else).</summary>
public class AttachmentBlob : TenantEntity
{
    public byte[] Content { get; set; } = [];
}

/// <summary>A teacher's plan for a course: an ordered list of topics. Several classes can follow one curriculum.</summary>
public class Curriculum : TenantEntity
{
    public Guid TeacherId { get; set; }
    public string Title { get; set; } = "";
    public string Subject { get; set; } = "";
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class CurriculumTopic : TenantEntity
{
    public Guid CurriculumId { get; set; }
    public int Position { get; set; }
    public string Title { get; set; } = "";
    public string? Details { get; set; }
    /// <summary>Teaching week (1-based) the topic is planned for, used for "on track / behind".</summary>
    public int? PlannedWeek { get; set; }
}

public enum TopicStatus { Partial = 1, Covered = 2 }

/// <summary>How far one class has got through one topic (progress is per class, not per curriculum).</summary>
public class TopicProgress : TenantEntity
{
    public Guid SeriesId { get; set; }
    public Guid TopicId { get; set; }
    public TopicStatus Status { get; set; }
    public Guid? SessionId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>The after-class wrap-up for one session: what was covered and a note.</summary>
public class LessonLog : TenantEntity
{
    public Guid SessionId { get; set; }
    public Guid SeriesId { get; set; }
    public string? Note { get; set; }
    public bool ShareNoteWithParents { get; set; }
    public List<Guid> CoveredTopicIds { get; set; } = [];
    public List<Guid> PartialTopicIds { get; set; } = [];
    public Guid? AuthorUserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum AttendanceStatus { Present = 1, Late = 2, Absent = 3 }

public class Attendance : TenantEntity
{
    public Guid SessionId { get; set; }
    public Guid StudentId { get; set; }
    public AttendanceStatus Status { get; set; }
    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A test, quiz or assignment a class sat. Scores stay private to teachers until it is released to families.</summary>
public class Assessment : TenantEntity
{
    public Guid SeriesId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal MaxScore { get; set; }
    public bool SharedWithParents { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One student's mark for one assessment. No row = not marked (absent or not yet entered).</summary>
public class AssessmentResult : TenantEntity
{
    public Guid AssessmentId { get; set; }
    public Guid StudentId { get; set; }
    public decimal Score { get; set; }
    public Guid? EnteredByUserId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Append-only history; feeds analytics now and AI features later.</summary>
public class DomainEvent : TenantEntity
{
    public string Type { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
