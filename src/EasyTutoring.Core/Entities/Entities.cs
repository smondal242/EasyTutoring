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

// ---- Tenant-owned tables ----
public class Teacher : TenantEntity
{
    public string Name { get; set; } = "";
    public string? Bio { get; set; }
    public string? PhotoUrl { get; set; }
}

public enum ClassStatus { Active = 1, Archived = 2 }

public class ClassSeries : TenantEntity
{
    public string Title { get; set; } = "";
    public string Subject { get; set; } = "";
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
    public string? Room { get; set; }
    public ClassStatus Status { get; set; } = ClassStatus.Active;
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

/// <summary>Append-only history; feeds analytics now and AI features later.</summary>
public class DomainEvent : TenantEntity
{
    public string Type { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
