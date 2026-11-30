namespace EasyTutoring.Api;

// ---------- Teacher / owner ----------
public record InviteTeacherDto(string Email);
public record TeacherDto(Guid Id, string Name, string? Bio, string? PhotoUrl, bool HasLogin, string? Email);

public record TeachClassDto(
    Guid Id, string Title, string Subject, DayOfWeek DayOfWeek, string StartTime, int DurationMinutes, string? Room,
    string TeacherName, int Enrolled, Guid? CurriculumId, string? CurriculumTitle, int TopicsCovered, int TopicsTotal,
    int CurrentWeek, int TotalWeeks, int PendingWrapUps, DateTimeOffset? NextSessionAt);

public record TeachSessionDto(Guid SessionId, Guid SeriesId, string ClassTitle, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    string? Room, bool WrappedUp);

/// <summary>Teacher home: their classes, sessions in the next 7 days, and recent sessions still waiting for a wrap-up.</summary>
public record TeachOverviewDto(IReadOnlyList<TeachClassDto> Classes, IReadOnlyList<TeachSessionDto> Upcoming,
    IReadOnlyList<TeachSessionDto> NeedsWrapUp);

public record RosterStudentDto(Guid StudentId, string FirstName, string? YearLevel, string? Notes, string ParentFirstNames,
    int Present, int Late, int Absent, ProgressDto? Progress = null, int HomeworkDone = 0, int HomeworkLate = 0, int HomeworkMissing = 0);
public record SessionRowDto(Guid SessionId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Status, bool IsPast, bool WrappedUp);
public record TopicRowDto(Guid Id, int Position, string Title, string? Details, int? PlannedWeek, string? Status, DateTimeOffset? UpdatedAt,
    IReadOnlyList<AttachmentDto>? Resources = null);
public record ClassCurriculumDto(Guid Id, string Title, bool CanEdit, int Covered, int Partial, int Total, int Behind,
    IReadOnlyList<TopicRowDto> Topics);
public record AttachmentDto(Guid Id, string FileName, long SizeBytes);
public record HomeworkDto(Guid Id, Guid SeriesId, Guid? SessionId, string Title, string? Instructions, DateOnly? DueDate, DateTimeOffset CreatedAt,
    IReadOnlyList<AttachmentDto> Attachments, IReadOnlyList<CompletionDto>? Completion = null);
/// <summary>Status: Done, Late or Missing. Students with no row are not marked yet.</summary>
public record CompletionDto(Guid StudentId, string Status);
public record ProgressDto(Guid Id, string Flag, string? Comment, bool Shared, DateTimeOffset CreatedAt, string? AuthorName);
public record AnnouncementDto(Guid Id, string Body, DateTimeOffset CreatedAt, string AuthorName);
public record CurriculumOptionDto(Guid Id, string Title, string Subject, string TeacherName);

public record TeachClassDetailDto(TeachClassDto Class, IReadOnlyList<RosterStudentDto> Roster, IReadOnlyList<SessionRowDto> Sessions,
    ClassCurriculumDto? Curriculum, IReadOnlyList<HomeworkDto> Homework, IReadOnlyList<CurriculumOptionDto> AssignableCurricula,
    IReadOnlyList<AnnouncementDto>? Announcements = null);

public record SaveHomeworkDto(string Title, string? Instructions, DateOnly? DueDate);
public record AssignCurriculumDto(Guid? CurriculumId);

public record WrapUpStudentDto(Guid StudentId, string FirstName, string? Notes, string? Status);
public record WrapUpDto(Guid SessionId, Guid SeriesId, string ClassTitle, DateTimeOffset StartsAt, bool WrappedUp,
    IReadOnlyList<WrapUpStudentDto> Students, IReadOnlyList<TopicRowDto> Topics, string? Note, bool ShareNoteWithParents,
    IReadOnlyList<Guid> CoveredTopicIds, IReadOnlyList<Guid> PartialTopicIds, IReadOnlyList<HomeworkDto> Homework);
public record AttendanceMarkDto(Guid StudentId, Core.Entities.AttendanceStatus Status);
public record SaveWrapUpDto(IReadOnlyList<AttendanceMarkDto>? Attendance, IReadOnlyList<Guid>? CoveredTopicIds,
    IReadOnlyList<Guid>? PartialTopicIds, string? Note, bool ShareNoteWithParents, SaveHomeworkDto? Homework);

// ---------- Curricula ----------
public record CurriculumSummaryDto(Guid Id, string Title, string Subject, string? Description, Guid TeacherId, string TeacherName,
    bool CanEdit, int TopicCount, IReadOnlyList<string> UsedBy);
public record CurriculumDetailDto(Guid Id, string Title, string Subject, string? Description, Guid TeacherId, string TeacherName,
    bool CanEdit, IReadOnlyList<TopicRowDto> Topics, IReadOnlyList<string> UsedBy);
public record TopicInputDto(Guid? Id, string Title, string? Details, int? PlannedWeek);
public record SaveCurriculumDto(string Title, string Subject, string? Description, IReadOnlyList<TopicInputDto>? Topics, Guid? TeacherId);

// ---------- Parent ----------
public record SharedNoteDto(DateTimeOffset SessionStartsAt, string Note);
public record LearningCurriculumDto(string Title, int Covered, int Total, int CurrentWeek, int TotalWeeks, IReadOnlyList<TopicRowDto> Topics);
public record LearningDto(Guid StudentId, string StudentName, Guid SeriesId, string ClassTitle, string TeacherName,
    IReadOnlyList<HomeworkDto> Homework, LearningCurriculumDto? Curriculum, IReadOnlyList<SharedNoteDto> Notes,
    int Present, int Late, int Absent, ProgressDto? Progress = null, IReadOnlyList<AnnouncementDto>? Announcements = null);

// ---------- Classroom tools (phase 2) ----------
public record CompletionMarkDto(Guid StudentId, Core.Entities.HomeworkStatus? Status);
public record MarkCompletionDto(IReadOnlyList<CompletionMarkDto> Marks);
public record SaveProgressDto(Core.Entities.ProgressFlag Flag, string? Comment, bool ShareWithParents);
public record SaveAnnouncementDto(string Body);

// ---------- Scores and term report (phase 3) ----------
/// <summary>A student's mark for an assessment. Teachers see every enrolled student's mark.</summary>
public record ScoreDto(Guid StudentId, decimal Score);
/// <summary>Teacher view of one assessment: its marks, the class average, and whether families can see it.</summary>
public record AssessmentDto(Guid Id, string Title, DateOnly Date, decimal MaxScore, bool Shared,
    IReadOnlyList<ScoreDto> Scores, decimal? AveragePercent);
public record SaveAssessmentDto(string Title, DateOnly Date, decimal MaxScore, bool ShareWithParents);
public record ScoreMarkDto(Guid StudentId, decimal? Score);
public record SaveScoresDto(IReadOnlyList<ScoreMarkDto>? Scores);

public record ReportAttendanceDto(int Present, int Late, int Absent, int? RatePercent);
public record ReportHomeworkDto(int Done, int Late, int Missing, int? RatePercent);
public record ReportTopicDto(string Title, string? Status);
public record ReportCurriculumDto(string Title, int Covered, int Partial, int Total, IReadOnlyList<ReportTopicDto> Topics);
public record ReportResultDto(string Title, DateOnly Date, decimal Score, decimal MaxScore, decimal? Percent);

/// <summary>
/// The printable term report for one student in one class. It only ever contains what the family may see:
/// released scores and check-ins the teacher chose to share. Teachers see exactly the same thing, so what they
/// print is what the family gets. No class averages and no other students.
/// </summary>
public record TermReportDto(string CentreName, string StudentName, string? YearLevel, string ClassTitle, string Subject,
    string TeacherName, DateOnly StartDate, DateOnly EndDate, int SessionsHeld, int SessionsTotal, DateTimeOffset GeneratedAt,
    ReportAttendanceDto Attendance, ReportHomeworkDto Homework, ReportCurriculumDto? Curriculum,
    IReadOnlyList<ReportResultDto> Results, IReadOnlyList<ProgressDto> CheckIns);
