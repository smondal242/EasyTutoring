namespace EasyTutoring.Api;

public record RequestLinkDto(string Email);
public record CreateTeacherDto(string Name, string? Bio, string? PhotoUrl);
public record CreateClassDto(
    string Title, Guid SubjectId, int? YearLevel, string? Description, Guid TeacherId, int Capacity,
    int PriceCents, string? PriceNote, DayOfWeek DayOfWeek, string StartTime, int DurationMinutes,
    DateOnly StartDate, DateOnly EndDate, Guid? RoomId);
/// <summary>Edit a class. Note (optional) is added to the message families receive.</summary>
public record UpdateClassDto(
    string Title, Guid SubjectId, int? YearLevel, string? Description, Guid TeacherId, int Capacity,
    int PriceCents, string? PriceNote, DayOfWeek DayOfWeek, string StartTime, int DurationMinutes,
    DateOnly StartDate, DateOnly EndDate, Guid? RoomId, string? Note);
public record DeleteClassDto(string? Note);
/// <summary>AmountCents null = everything outstanding for that enrolment ("Mark as paid").</summary>
public record RecordPaymentDto(int? AmountCents, string? Note);
public record StudentRefDto(Guid StudentId);
public record InviteParentDto(string Email, string Name, string StudentFirstName, string? YearLevel);
/// <summary>Platform admin: Slug may be blank, then it is derived from the name.</summary>
public record CreateCentreDto(string Name, string? Slug, string OwnerName, string OwnerEmail);
public record AddOwnerDto(string Name, string Email);

public record MyClassStatus(Guid StudentId, string State, Guid? EnrolmentId, Guid? WaitlistId, DateTimeOffset? OfferExpiresAt);

public record ClassDto(
    Guid Id, string Title, Guid SubjectId, string Subject, int? YearLevel, string? YearLabel, string? Description,
    Guid TeacherId, string TeacherName, string? TeacherBio,
    int Capacity, int Enrolled, int SeatsLeft, int WaitlistCount,
    int PriceCents, string PriceNote,
    DayOfWeek DayOfWeek, string StartTime, int DurationMinutes,
    DateOnly StartDate, DateOnly EndDate, string? Room, Guid? RoomId, string? VenueName, string? VenueAddress,
    IReadOnlyList<MyClassStatus> Mine);

public record CalendarItemDto(
    Guid SessionId, Guid SeriesId, string Title, string Subject, string TeacherName,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Room, string Status);

public record StudentEnrolmentDto(Guid EnrolmentId, Guid SeriesId, string Title, DayOfWeek DayOfWeek, string StartTime, string TeacherName);
public record StudentWaitlistDto(Guid WaitlistId, Guid SeriesId, string Title, string Status, int? Position, DateTimeOffset? OfferExpiresAt);
public record StudentDto(Guid Id, string FirstName, string? YearLevel,
    IReadOnlyList<StudentEnrolmentDto> Enrolments, IReadOnlyList<StudentWaitlistDto> Waitlist);

public record NotificationDto(Guid Id, string Type, string Title, string Body, DateTimeOffset CreatedAt, bool Read);

public record ClassFillDto(Guid ClassId, string Title, int Capacity, int Enrolled, int WaitlistCount, double FillRate);
public record AnalyticsSummaryDto(
    int ActiveClasses, int TotalSeats, int FilledSeats, double FillRate,
    int WaitingFamilies, int OutstandingOffers, int EmptySeatValueCents,
    IReadOnlyList<ClassFillDto> Classes);

// ---------- Venues and rooms (owner only) ----------
/// <summary>A room with the active classes that use it.</summary>
public record RoomDto(Guid Id, string Name, int? Capacity, bool Archived, IReadOnlyList<string> UsedBy);
public record VenueDto(Guid Id, string Name, string? Address, bool Archived, IReadOnlyList<RoomDto> Rooms);
public record SaveVenueDto(string Name, string? Address, bool Archived);
public record SaveRoomDto(string Name, int? Capacity, bool Archived);

// ---------- Subjects (owner only) ----------
/// <summary>A subject with the active classes that use it.</summary>
public record SubjectDto(Guid Id, string Name, bool Archived, IReadOnlyList<string> UsedBy);
public record SaveSubjectDto(string Name, bool Archived);
