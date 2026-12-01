using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>A result that may carry a value (for queries) as well as an outcome.</summary>
public sealed record Res<T>(Outcome Outcome, T? Value = default, string? Message = null)
{
    public static implicit operator Res<T>(Outcome o) => new(o);
}

/// <summary>
/// Who may see or change teaching content:
///  - the owner: every class;
///  - a teacher: only classes whose TeacherId is their own teacher profile;
///  - a parent: read-only, only classes one of their children is actively enrolled in.
/// </summary>
public sealed class TeachingAccess(AppDbContext db, TenantContext tenant)
{
    private Guid? _teacherId;
    private bool _loaded;

    public bool IsOwner => tenant.IsOwner;
    public bool IsTeacherRole => tenant.Role == Role.Teacher;

    /// <summary>The teacher profile linked to the signed-in user (an owner who also teaches can have one too).</summary>
    public async Task<Guid?> MyTeacherIdAsync(CancellationToken ct)
    {
        if (_loaded) return _teacherId;
        _teacherId = tenant.UserId is { } uid
            ? await db.Teachers.Where(t => t.UserId == uid).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
            : null;
        _loaded = true;
        return _teacherId;
    }

    public async Task<bool> CanTeachAnythingAsync(CancellationToken ct) => IsOwner || await MyTeacherIdAsync(ct) is not null;

    /// <summary>The active class, if the caller may manage it (owner, or the class's teacher).</summary>
    public async Task<ClassSeries?> TeachableSeriesAsync(Guid seriesId, CancellationToken ct)
    {
        var s = await db.ClassSeries.FirstOrDefaultAsync(x => x.Id == seriesId && x.Status == ClassStatus.Active, ct);
        if (s is null) return null;
        if (IsOwner) return s;
        return await MyTeacherIdAsync(ct) is { } me && s.TeacherId == me ? s : null;
    }

    public IQueryable<ClassSeries> TeachableSeries(Guid? myTeacherId)
        => db.ClassSeries.Where(s => s.Status == ClassStatus.Active && (IsOwner || s.TeacherId == myTeacherId));

    /// <summary>Students of the signed-in parent who are actively enrolled in the class.</summary>
    public async Task<bool> ParentCanSeeSeriesAsync(Guid seriesId, CancellationToken ct)
    {
        if (tenant.Role != Role.Parent || tenant.UserId is not { } uid) return false;
        return await (from g in db.StudentGuardians
                      join e in db.Enrolments on g.StudentId equals e.StudentId
                      where g.UserId == uid && e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active
                      select e.Id).AnyAsync(ct);
    }

    /// <summary>Curricula the caller may edit: the owner edits all, a teacher edits their own.</summary>
    public async Task<bool> CanEditCurriculumAsync(Curriculum c, CancellationToken ct)
        => IsOwner || (await MyTeacherIdAsync(ct) is { } me && c.TeacherId == me);
}

public sealed class TeachingService(AppDbContext db, TenantContext tenant, TimeProvider clock, TeachingAccess access, IFileStore files)
{
    public const int MaxFileBytes = 10 * 1024 * 1024;
    public const int MaxAttachmentsPerHomework = 5;
    private DateTimeOffset Now => clock.GetUtcNow();

    // ================= Teacher: overview and class page =================

    public async Task<Res<TeachOverviewDto>> OverviewAsync(CancellationToken ct)
    {
        if (!await access.CanTeachAnythingAsync(ct)) return Outcome.Forbidden;
        var me = await access.MyTeacherIdAsync(ct);
        // An owner who also teaches sees their own classes here; an owner who does not teach sees every class.
        var series = await db.ClassSeries.AsNoTracking()
            .Where(s => s.Status == ClassStatus.Active && (me == null ? access.IsOwner : s.TeacherId == me))
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).ToListAsync(ct);
        var classes = await SummariesAsync(series, ct);

        var ids = series.Select(s => s.Id).ToList();
        var rooms = await db.LoadRoomInfoAsync(ct);
        var titles = series.ToDictionary(s => s.Id);
        var now = Now;
        var sessions = await db.ClassSessions.AsNoTracking()
            .Where(x => ids.Contains(x.SeriesId) && x.Status == SessionStatus.Scheduled
                        && x.StartsAt >= now.AddDays(-14) && x.StartsAt < now.AddDays(7))
            .OrderBy(x => x.StartsAt).ToListAsync(ct);
        var logged = await LoggedSessionIdsAsync(sessions.Select(x => x.Id).ToList(), ct);
        TeachSessionDto Row(ClassSession x) => new(x.Id, x.SeriesId, titles[x.SeriesId].Title, x.StartsAt, x.EndsAt,
            RoomLabel(rooms, titles[x.SeriesId].RoomId), logged.Contains(x.Id));

        return new Res<TeachOverviewDto>(Outcome.Ok, new TeachOverviewDto(classes,
            sessions.Where(x => x.EndsAt > now).Select(Row).ToList(),
            sessions.Where(x => x.EndsAt <= now && !logged.Contains(x.Id)).OrderByDescending(x => x.StartsAt).Select(Row).ToList()));
    }

    public async Task<Res<TeachClassDetailDto>> ClassAsync(Guid seriesId, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return Outcome.NotFound;
        var summary = (await SummariesAsync([series], ct)).Single();
        var now = Now;

        var enrolled = await (from e in db.Enrolments
                              join s in db.Students on e.StudentId equals s.Id
                              where e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active
                              orderby s.FirstName
                              select s).AsNoTracking().ToListAsync(ct);
        var studentIds = enrolled.Select(s => s.Id).ToList();
        var parents = await (from g in db.StudentGuardians
                             join u in db.Users on g.UserId equals u.Id
                             where studentIds.Contains(g.StudentId)
                             select new { g.StudentId, u.Name }).ToListAsync(ct);
        var sessions = await db.ClassSessions.AsNoTracking().Where(x => x.SeriesId == seriesId)
            .OrderBy(x => x.StartsAt).ToListAsync(ct);
        var sessionIds = sessions.Select(x => x.Id).ToList();
        var attendance = await db.Attendance.AsNoTracking()
            .Where(a => sessionIds.Contains(a.SessionId)).ToListAsync(ct);
        var logged = await LoggedSessionIdsAsync(sessionIds, ct);
        var homework = await HomeworkForAsync([seriesId], 100, null, ct);
        var completions = homework.SelectMany(h => h.Completion ?? []).ToList();
        var latestProgress = await LatestProgressAsync(seriesId, studentIds, sharedOnly: false, ct);

        var roster = enrolled.Select(s =>
        {
            var mine = attendance.Where(a => a.StudentId == s.Id).ToList();
            var parentNames = string.Join(", ", parents.Where(p => p.StudentId == s.Id)
                .Select(p => p.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? p.Name).Distinct());
            return new RosterStudentDto(s.Id, s.FirstName, s.YearLevel, s.Notes, parentNames,
                mine.Count(a => a.Status == AttendanceStatus.Present), mine.Count(a => a.Status == AttendanceStatus.Late),
                mine.Count(a => a.Status == AttendanceStatus.Absent), latestProgress.GetValueOrDefault(s.Id),
                completions.Count(c => c.StudentId == s.Id && c.Status == "Done"), completions.Count(c => c.StudentId == s.Id && c.Status == "Late"),
                completions.Count(c => c.StudentId == s.Id && c.Status == "Missing"));
        }).ToList();

        var sessionRows = sessions.Select(x => new SessionRowDto(x.Id, x.StartsAt, x.EndsAt, x.Status.ToString(),
            x.StartsAt <= now, logged.Contains(x.Id))).ToList();

        var me = await access.MyTeacherIdAsync(ct);
        var options = await (from c in db.Curricula
                             join t in db.Teachers on c.TeacherId equals t.Id
                             where access.IsOwner || c.TeacherId == me
                             orderby c.Title
                             select new CurriculumOptionDto(c.Id, c.Title, c.Subject, t.Name)).ToListAsync(ct);

        return new Res<TeachClassDetailDto>(Outcome.Ok, new TeachClassDetailDto(summary, roster, sessionRows,
            await ClassCurriculumAsync(series, summary.CurrentWeek, ct), homework, options,
            (await AnnouncementsAsync([seriesId], 50, ct)).Select(x => x.Dto).ToList()));
    }

    // ================= Homework and files =================

    public async Task<Res<Guid>> CreateHomeworkAsync(Guid seriesId, SaveHomeworkDto dto, Guid? sessionId, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return Outcome.NotFound;
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);

        var hw = new Homework
        {
            SeriesId = seriesId, SessionId = sessionId, Title = dto.Title.Trim(), Instructions = Clean(dto.Instructions),
            DueDate = dto.DueDate, CreatedByUserId = tenant.UserId, CreatedAt = Now
        };
        db.Homework.Add(hw);
        await NotifyClassParentsAsync(seriesId, "homework_set", $"New homework: {series.Title}",
            $"{hw.Title}{(hw.DueDate is { } d ? $", due {d.ToString("ddd d MMM", Au)}" : "")}. Open the class page to see the details.", ct);
        LogEvent("HomeworkSet", new { hw.Id, seriesId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, hw.Id, "Homework posted. Families have been notified.");
    }

    public async Task<Result> UpdateHomeworkAsync(Guid homeworkId, SaveHomeworkDto dto, CancellationToken ct)
    {
        var hw = await db.Homework.FirstOrDefaultAsync(h => h.Id == homeworkId, ct);
        if (hw is null || await access.TeachableSeriesAsync(hw.SeriesId, ct) is null) return new(Outcome.NotFound);
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);
        hw.Title = dto.Title.Trim();
        hw.Instructions = Clean(dto.Instructions);
        hw.DueDate = dto.DueDate;
        hw.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, hw.Id, "Homework updated.");
    }

    public async Task<Result> DeleteHomeworkAsync(Guid homeworkId, CancellationToken ct)
    {
        var hw = await db.Homework.FirstOrDefaultAsync(h => h.Id == homeworkId, ct);
        if (hw is null || await access.TeachableSeriesAsync(hw.SeriesId, ct) is null) return new(Outcome.NotFound);
        var attachments = await db.Attachments.Where(a => a.HomeworkId == homeworkId).ToListAsync(ct);
        foreach (var a in attachments) await files.DeleteAsync(a.Id, ct);
        db.Attachments.RemoveRange(attachments);
        db.Homework.Remove(hw);
        LogEvent("HomeworkDeleted", new { hw.Id, hw.SeriesId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, hw.Id, "Homework deleted.");
    }

    public async Task<Res<AttachmentDto>> AddAttachmentAsync(Guid homeworkId, string fileName, byte[] content, CancellationToken ct)
    {
        var hw = await db.Homework.FirstOrDefaultAsync(h => h.Id == homeworkId, ct);
        if (hw is null || await access.TeachableSeriesAsync(hw.SeriesId, ct) is null) return Outcome.NotFound;
        if (await db.Attachments.CountAsync(a => a.HomeworkId == homeworkId, ct) >= MaxAttachmentsPerHomework)
            return new(Outcome.Invalid, Message: $"A homework can have at most {MaxAttachmentsPerHomework} files.");
        return await SaveFileAsync(new Attachment { HomeworkId = homeworkId }, fileName, content, ct);
    }

    /// <summary>A reusable resource (worksheet, notes) on a curriculum topic: every class following the curriculum sees it.</summary>
    public async Task<Res<AttachmentDto>> AddTopicResourceAsync(Guid topicId, string fileName, byte[] content, CancellationToken ct)
    {
        var curriculum = await (from t in db.CurriculumTopics join c in db.Curricula on t.CurriculumId equals c.Id
                                where t.Id == topicId select c).FirstOrDefaultAsync(ct);
        if (curriculum is null || !await access.CanEditCurriculumAsync(curriculum, ct)) return Outcome.NotFound;
        if (await db.Attachments.CountAsync(a => a.TopicId == topicId, ct) >= MaxAttachmentsPerHomework)
            return new(Outcome.Invalid, Message: $"A topic can have at most {MaxAttachmentsPerHomework} files.");
        return await SaveFileAsync(new Attachment { TopicId = topicId }, fileName, content, ct);
    }

    private async Task<Res<AttachmentDto>> SaveFileAsync(Attachment a, string fileName, byte[] content, CancellationToken ct)
    {
        if (content.Length == 0) return new(Outcome.Invalid, Message: "The file is empty.");
        if (content.Length > MaxFileBytes) return new(Outcome.Invalid, Message: "PDFs can be at most 10 MB.");
        if (!IsPdf(content)) return new(Outcome.Invalid, Message: "Only PDF files can be attached.");
        a.FileName = SafeFileName(fileName);
        a.ContentType = "application/pdf";
        a.SizeBytes = content.Length;
        a.UploadedByUserId = tenant.UserId;
        a.UploadedAt = Now;
        db.Attachments.Add(a);
        await db.SaveChangesAsync(ct);          // the blob row references the attachment row
        await files.SaveAsync(a.Id, content, ct);
        return new(Outcome.Ok, new AttachmentDto(a.Id, a.FileName, a.SizeBytes), $"{a.FileName} attached.");
    }

    public async Task<Result> DeleteAttachmentAsync(Guid attachmentId, CancellationToken ct)
    {
        var a = await db.Attachments.FirstOrDefaultAsync(x => x.Id == attachmentId, ct);
        if (a is null || !await CanManageFileAsync(a, ct)) return new(Outcome.NotFound);
        await files.DeleteAsync(a.Id, ct);
        db.Attachments.Remove(a);
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, a.Id, $"{a.FileName} removed.");
    }

    /// <summary>File for download: its teacher/owner, or a parent with a child enrolled in that class. Anyone else: not found.</summary>
    public async Task<(Attachment Meta, byte[] Content)?> DownloadAsync(Guid attachmentId, CancellationToken ct)
    {
        var a = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attachmentId, ct);
        if (a is null || !await CanViewFileAsync(a, ct)) return null;
        var bytes = await files.ReadAsync(a.Id, ct);
        return bytes is null ? null : (a, bytes);
    }

    /// <summary>Homework file: the class's teacher or owner. Topic resource: whoever can edit that curriculum.</summary>
    private async Task<bool> CanManageFileAsync(Attachment a, CancellationToken ct)
    {
        if (a.HomeworkId is { } hid)
        {
            var seriesId = await db.Homework.Where(h => h.Id == hid).Select(h => h.SeriesId).FirstAsync(ct);
            return await access.TeachableSeriesAsync(seriesId, ct) is not null;
        }
        var curriculum = await (from t in db.CurriculumTopics join c in db.Curricula on t.CurriculumId equals c.Id
                                where t.Id == a.TopicId select c).FirstAsync(ct);
        return await access.CanEditCurriculumAsync(curriculum, ct);
    }

    /// <summary>
    /// Homework file: the class's teacher/owner, or parents of a child enrolled in it.
    /// Topic resource: anyone who can manage it, plus the teacher and parents of any class following that curriculum.
    /// </summary>
    private async Task<bool> CanViewFileAsync(Attachment a, CancellationToken ct)
    {
        if (await CanManageFileAsync(a, ct)) return true;
        List<Guid> seriesIds = a.HomeworkId is { } hid
            ? await db.Homework.Where(h => h.Id == hid).Select(h => h.SeriesId).ToListAsync(ct)
            : await (from t in db.CurriculumTopics join s in db.ClassSeries on t.CurriculumId equals s.CurriculumId
                     where t.Id == a.TopicId && s.Status == ClassStatus.Active select s.Id).ToListAsync(ct);
        foreach (var id in seriesIds)
            if (await access.TeachableSeriesAsync(id, ct) is not null || await access.ParentCanSeeSeriesAsync(id, ct)) return true;
        return false;
    }

    // ================= After-class wrap-up =================

    public async Task<Res<WrapUpDto>> GetWrapUpAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await db.ClassSessions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null) return Outcome.NotFound;
        var series = await access.TeachableSeriesAsync(session.SeriesId, ct);
        if (series is null) return Outcome.NotFound;

        var log = await db.LessonLogs.AsNoTracking().FirstOrDefaultAsync(l => l.SessionId == sessionId, ct);
        var marks = await db.Attendance.AsNoTracking().Where(a => a.SessionId == sessionId)
            .ToDictionaryAsync(a => a.StudentId, a => a.Status, ct);
        var students = await (from e in db.Enrolments
                              join s in db.Students on e.StudentId equals s.Id
                              where e.SeriesId == series.Id && e.Status == EnrolmentStatus.Active
                              orderby s.FirstName
                              select new { s.Id, s.FirstName, s.Notes }).ToListAsync(ct);
        // Students marked for this session but since withdrawn still show, so history is not lost.
        var extra = marks.Keys.Except(students.Select(s => s.Id)).ToList();
        var extraStudents = await db.Students.AsNoTracking().Where(s => extra.Contains(s.Id))
            .Select(s => new { s.Id, s.FirstName, s.Notes }).ToListAsync(ct);

        var curriculum = await ClassCurriculumAsync(series, 0, ct);
        var homework = (await HomeworkForAsync([series.Id], 100, null, ct)).Where(h => h.SessionId == sessionId).ToList();
        return new Res<WrapUpDto>(Outcome.Ok, new WrapUpDto(sessionId, series.Id, series.Title, session.StartsAt, log is not null,
            students.Concat(extraStudents).Select(s => new WrapUpStudentDto(s.Id, s.FirstName, s.Notes,
                marks.TryGetValue(s.Id, out var m) ? m.ToString() : null)).ToList(),
            curriculum?.Topics ?? [], log?.Note, log?.ShareNoteWithParents ?? false,
            log?.CoveredTopicIds ?? [], log?.PartialTopicIds ?? [], homework));
    }

    public async Task<Res<Guid?>> SaveWrapUpAsync(Guid sessionId, SaveWrapUpDto dto, CancellationToken ct)
    {
        var session = await db.ClassSessions.FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null) return Outcome.NotFound;
        var series = await access.TeachableSeriesAsync(session.SeriesId, ct);
        if (series is null) return Outcome.NotFound;
        if (session.StartsAt > Now.AddHours(1)) return new(Outcome.Invalid, Message: "You can wrap up a lesson once it has started.");
        if (dto.Note?.Length > 4000) return new(Outcome.Invalid, Message: "The lesson note can be at most 4000 characters.");

        var covered = (dto.CoveredTopicIds ?? []).Distinct().ToList();
        var partial = (dto.PartialTopicIds ?? []).Distinct().Except(covered).ToList();
        var topicIds = series.CurriculumId is { } cid
            ? await db.CurriculumTopics.Where(t => t.CurriculumId == cid).Select(t => t.Id).ToListAsync(ct)
            : [];
        if (covered.Concat(partial).Any(id => !topicIds.Contains(id)))
            return new(Outcome.Invalid, Message: "Some topics are not part of this class's curriculum.");

        // Attendance: only students in the class (or already marked for this session) can be marked.
        var marks = (dto.Attendance ?? []).GroupBy(a => a.StudentId).Select(g => g.Last()).ToList();
        var allowed = await db.Enrolments.Where(e => e.SeriesId == series.Id && e.Status == EnrolmentStatus.Active)
            .Select(e => e.StudentId).ToListAsync(ct);
        var existing = await db.Attendance.Where(a => a.SessionId == sessionId).ToListAsync(ct);
        allowed.AddRange(existing.Select(a => a.StudentId));
        if (marks.Any(m => !allowed.Contains(m.StudentId) || !Enum.IsDefined(m.Status)))
            return new(Outcome.Invalid, Message: "Attendance can only be marked for students in this class.");

        Guid? homeworkId = null;
        if (dto.Homework is { } hwDto && !string.IsNullOrWhiteSpace(hwDto.Title) && Validate(hwDto) is { } hwError)
            return new(Outcome.Invalid, Message: hwError);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var m in marks)
        {
            var row = existing.FirstOrDefault(a => a.StudentId == m.StudentId);
            if (row is null) db.Attendance.Add(new Attendance { SessionId = sessionId, StudentId = m.StudentId, Status = m.Status, RecordedAt = Now });
            else { row.Status = m.Status; row.RecordedAt = Now; }
        }

        var log = await db.LessonLogs.FirstOrDefaultAsync(l => l.SessionId == sessionId, ct);
        if (log is null) { log = new LessonLog { SessionId = sessionId, SeriesId = series.Id }; db.LessonLogs.Add(log); }
        log.Note = Clean(dto.Note);
        log.ShareNoteWithParents = dto.ShareNoteWithParents && log.Note is not null;
        log.CoveredTopicIds = covered;
        log.PartialTopicIds = partial;
        log.AuthorUserId = tenant.UserId;
        log.UpdatedAt = Now;

        // Topic progress for the class. Unticking a topic only reverts progress this same lesson recorded.
        var progress = await db.TopicProgress.Where(p => p.SeriesId == series.Id).ToListAsync(ct);
        foreach (var p in progress.Where(p => p.SessionId == sessionId && !covered.Contains(p.TopicId) && !partial.Contains(p.TopicId)))
            db.TopicProgress.Remove(p);
        void Set(Guid topicId, TopicStatus status)
        {
            var p = progress.FirstOrDefault(x => x.TopicId == topicId);
            if (p is null) db.TopicProgress.Add(new TopicProgress { SeriesId = series.Id, TopicId = topicId, Status = status, SessionId = sessionId, UpdatedAt = Now });
            else if (p.Status != TopicStatus.Covered || status == TopicStatus.Covered || p.SessionId == sessionId)
            { p.Status = status; p.SessionId = sessionId; p.UpdatedAt = Now; }
        }
        foreach (var id in covered) Set(id, TopicStatus.Covered);
        foreach (var id in partial) Set(id, TopicStatus.Partial);
        LogEvent("LessonWrappedUp", new { sessionId, seriesId = series.Id, covered = covered.Count, partial = partial.Count, marked = marks.Count });
        await db.SaveChangesAsync(ct);

        if (dto.Homework is { } hw && !string.IsNullOrWhiteSpace(hw.Title))
        {
            var created = await CreateHomeworkAsync(series.Id, hw, sessionId, ct);
            if (created.Outcome != Outcome.Ok) return new(created.Outcome, Message: created.Message);
            homeworkId = created.Value;
        }
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, homeworkId, homeworkId is null ? "Lesson wrapped up." : "Lesson wrapped up and homework posted.");
    }

    // ================= Parent view =================

    public async Task<IReadOnlyList<LearningDto>> LearningAsync(CancellationToken ct)
    {
        if (tenant.Role != Role.Parent || tenant.UserId is not { } uid) return [];
        var rows = await (from g in db.StudentGuardians
                          join e in db.Enrolments on g.StudentId equals e.StudentId
                          join s in db.Students on e.StudentId equals s.Id
                          join c in db.ClassSeries on e.SeriesId equals c.Id
                          join t in db.Teachers on c.TeacherId equals t.Id
                          where g.UserId == uid && e.Status == EnrolmentStatus.Active && c.Status == ClassStatus.Active
                          orderby s.FirstName, c.Title
                          select new { Student = s, Series = c, TeacherName = t.Name }).AsNoTracking().ToListAsync(ct);
        var seriesIds = rows.Select(r => r.Series.Id).Distinct().ToList();
        var homework = await HomeworkForAsync(seriesIds, 200, rows.Select(r => r.Student.Id).ToHashSet(), ct);
        var announcements = await AnnouncementsAsync(seriesIds, 200, ct);
        var notes = await (from l in db.LessonLogs
                           join x in db.ClassSessions on l.SessionId equals x.Id
                           where seriesIds.Contains(l.SeriesId) && l.ShareNoteWithParents && l.Note != null
                           orderby x.StartsAt descending
                           select new { l.SeriesId, x.StartsAt, l.Note }).ToListAsync(ct);
        var studentIds = rows.Select(r => r.Student.Id).Distinct().ToList();
        var attendance = await (from a in db.Attendance
                                join x in db.ClassSessions on a.SessionId equals x.Id
                                where studentIds.Contains(a.StudentId)
                                select new { a.StudentId, x.SeriesId, a.Status }).ToListAsync(ct);

        var result = new List<LearningDto>();
        foreach (var r in rows)
        {
            var weeks = await WeeksAsync(r.Series.Id, ct);
            var curriculum = await ClassCurriculumAsync(r.Series, weeks.Current, ct);
            var mine = attendance.Where(a => a.StudentId == r.Student.Id && a.SeriesId == r.Series.Id).ToList();
            var progress = (await LatestProgressAsync(r.Series.Id, [r.Student.Id], sharedOnly: true, ct)).GetValueOrDefault(r.Student.Id);
            result.Add(new LearningDto(r.Student.Id, r.Student.FirstName, r.Series.Id, r.Series.Title, r.TeacherName,
                // Each child sees only their own hand-in status.
                homework.Where(h => h.SeriesId == r.Series.Id).Take(20)
                    .Select(h => h with { Completion = (h.Completion ?? []).Where(c => c.StudentId == r.Student.Id).ToList() }).ToList(),
                curriculum is null ? null : new LearningCurriculumDto(curriculum.Title, curriculum.Covered, curriculum.Total,
                    weeks.Current, weeks.Total, curriculum.Topics),
                notes.Where(n => n.SeriesId == r.Series.Id).Take(5).Select(n => new SharedNoteDto(n.StartsAt, n.Note!)).ToList(),
                mine.Count(a => a.Status == AttendanceStatus.Present), mine.Count(a => a.Status == AttendanceStatus.Late),
                mine.Count(a => a.Status == AttendanceStatus.Absent), progress,
                announcements.Where(x => x.SeriesId == r.Series.Id).Take(10).Select(x => x.Dto).ToList()));
        }
        return result;
    }

    // ================= internals =================

    private static readonly System.Globalization.CultureInfo Au = System.Globalization.CultureInfo.GetCultureInfo("en-AU");

    private async Task<List<TeachClassDto>> SummariesAsync(IReadOnlyList<ClassSeries> series, CancellationToken ct)
    {
        var ids = series.Select(s => s.Id).ToList();
        var rooms = await db.LoadRoomInfoAsync(ct);
        var subjectNames = await db.LoadSubjectNamesAsync(ct);
        var teacherNames = await db.Teachers.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var enrolled = await db.Enrolments.Where(e => ids.Contains(e.SeriesId) && e.Status == EnrolmentStatus.Active)
            .GroupBy(e => e.SeriesId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var curriculumIds = series.Where(s => s.CurriculumId != null).Select(s => s.CurriculumId!.Value).Distinct().ToList();
        var curricula = await db.Curricula.AsNoTracking().Where(c => curriculumIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Title, ct);
        var topicCounts = await db.CurriculumTopics.Where(t => curriculumIds.Contains(t.CurriculumId))
            .GroupBy(t => t.CurriculumId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var covered = await (from p in db.TopicProgress
                             join t in db.CurriculumTopics on p.TopicId equals t.Id
                             join s in db.ClassSeries on p.SeriesId equals s.Id
                             where ids.Contains(p.SeriesId) && p.Status == TopicStatus.Covered && t.CurriculumId == s.CurriculumId
                             group p by p.SeriesId into g
                             select new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var now = Now;
        var sessions = await db.ClassSessions.AsNoTracking()
            .Where(x => ids.Contains(x.SeriesId) && x.Status == SessionStatus.Scheduled)
            .Select(x => new { x.Id, x.SeriesId, x.StartsAt, x.EndsAt }).ToListAsync(ct);
        var logged = await LoggedSessionIdsAsync(sessions.Select(x => x.Id).ToList(), ct);

        return series.Select(s =>
        {
            var mine = sessions.Where(x => x.SeriesId == s.Id).ToList();
            var cid = s.CurriculumId;
            return new TeachClassDto(s.Id, s.Title, subjectNames.GetValueOrDefault(s.SubjectId, ""), s.DayOfWeek, s.StartTime.ToString("HH:mm"), s.DurationMinutes, RoomLabel(rooms, s.RoomId),
                teacherNames.GetValueOrDefault(s.TeacherId, ""), enrolled.GetValueOrDefault(s.Id), cid,
                cid is { } c1 ? curricula.GetValueOrDefault(c1) : null, covered.GetValueOrDefault(s.Id),
                cid is { } c2 ? topicCounts.GetValueOrDefault(c2) : 0,
                mine.Count(x => x.StartsAt <= now), mine.Count,
                mine.Count(x => x.EndsAt <= now && x.StartsAt >= now.AddDays(-14) && !logged.Contains(x.Id)),
                mine.Where(x => x.StartsAt > now).OrderBy(x => x.StartsAt).Select(x => (DateTimeOffset?)x.StartsAt).FirstOrDefault());
        }).ToList();
    }

    private static string? RoomLabel(Dictionary<Guid, RoomInfo> rooms, Guid? id)
        => id is { } rid && rooms.TryGetValue(rid, out var r) ? r.Label : null;

    private async Task<(int Current, int Total)> WeeksAsync(Guid seriesId, CancellationToken ct)
    {
        var now = Now;
        var all = await db.ClassSessions.Where(x => x.SeriesId == seriesId && x.Status == SessionStatus.Scheduled)
            .Select(x => x.StartsAt).ToListAsync(ct);
        return (all.Count(x => x <= now), all.Count);
    }

    private async Task<ClassCurriculumDto?> ClassCurriculumAsync(ClassSeries series, int currentWeek, CancellationToken ct)
    {
        if (series.CurriculumId is not { } cid) return null;
        var c = await db.Curricula.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cid, ct);
        if (c is null) return null;
        var topics = await db.CurriculumTopics.AsNoTracking().Where(t => t.CurriculumId == cid).OrderBy(t => t.Position).ToListAsync(ct);
        var progress = await db.TopicProgress.AsNoTracking().Where(p => p.SeriesId == series.Id)
            .ToDictionaryAsync(p => p.TopicId, ct);
        var resources = await TopicResourcesAsync(topics.Select(t => t.Id).ToList(), ct);
        var rows = topics.Select(t => new TopicRowDto(t.Id, t.Position, t.Title, t.Details, t.PlannedWeek,
            progress.TryGetValue(t.Id, out var p) ? p.Status.ToString() : null, p?.UpdatedAt, resources.GetValueOrDefault(t.Id) ?? [])).ToList();
        if (currentWeek == 0) currentWeek = (await WeeksAsync(series.Id, ct)).Current;
        return new ClassCurriculumDto(c.Id, c.Title, await access.CanEditCurriculumAsync(c, ct),
            rows.Count(r => r.Status == "Covered"), rows.Count(r => r.Status == "Partial"), rows.Count,
            rows.Count(r => r.PlannedWeek is { } w && w <= currentWeek && r.Status != "Covered"), rows);
    }

    /// <param name="onlyStudents">When set (parent view), completion rows for other students are not loaded.</param>
    private async Task<List<HomeworkDto>> HomeworkForAsync(IReadOnlyCollection<Guid> seriesIds, int take,
        IReadOnlySet<Guid>? onlyStudents, CancellationToken ct)
    {
        var hws = await db.Homework.AsNoTracking().Where(h => seriesIds.Contains(h.SeriesId))
            .OrderByDescending(h => h.CreatedAt).Take(take).ToListAsync(ct);
        var ids = hws.Select(h => h.Id).ToList();
        var atts = await db.Attachments.AsNoTracking().Where(a => a.HomeworkId != null && ids.Contains(a.HomeworkId.Value))
            .OrderBy(a => a.UploadedAt)
            .Select(a => new { a.HomeworkId, Dto = new AttachmentDto(a.Id, a.FileName, a.SizeBytes) }).ToListAsync(ct);
        var completionQuery = db.HomeworkCompletions.AsNoTracking().Where(c => ids.Contains(c.HomeworkId));
        if (onlyStudents is not null)
        {
            var allowed = onlyStudents.ToList();
            completionQuery = completionQuery.Where(c => allowed.Contains(c.StudentId));
        }
        var completion = await completionQuery.Select(c => new { c.HomeworkId, c.StudentId, c.Status }).ToListAsync(ct);
        return hws.Select(h => new HomeworkDto(h.Id, h.SeriesId, h.SessionId, h.Title, h.Instructions, h.DueDate, h.CreatedAt,
            atts.Where(a => a.HomeworkId == h.Id).Select(a => a.Dto).ToList(),
            completion.Where(c => c.HomeworkId == h.Id).Select(c => new CompletionDto(c.StudentId, c.Status.ToString())).ToList())).ToList();
    }

    private async Task<Dictionary<Guid, List<AttachmentDto>>> TopicResourcesAsync(List<Guid> topicIds, CancellationToken ct)
        => (await db.Attachments.AsNoTracking().Where(a => a.TopicId != null && topicIds.Contains(a.TopicId.Value))
                .OrderBy(a => a.UploadedAt)
                .Select(a => new { TopicId = a.TopicId!.Value, Dto = new AttachmentDto(a.Id, a.FileName, a.SizeBytes) })
                .ToListAsync(ct))
            .GroupBy(x => x.TopicId).ToDictionary(g => g.Key, g => g.Select(x => x.Dto).ToList());

    /// <summary>Latest progress note per student in the class (parents: only shared ones).</summary>
    private async Task<Dictionary<Guid, ProgressDto>> LatestProgressAsync(Guid seriesId, List<Guid> studentIds, bool sharedOnly, CancellationToken ct)
    {
        var notes = await (from n in db.ProgressNotes
                           join u in db.Users on n.AuthorUserId equals u.Id into authors
                           from u in authors.DefaultIfEmpty()
                           where n.SeriesId == seriesId && studentIds.Contains(n.StudentId) && (!sharedOnly || n.SharedWithParents)
                           orderby n.CreatedAt descending
                           select new { n.StudentId, n.Id, n.Flag, n.Comment, n.SharedWithParents, n.CreatedAt, Author = u != null ? u.Name : null })
            .ToListAsync(ct);
        return notes.GroupBy(n => n.StudentId).ToDictionary(g => g.Key, g =>
        {
            var n = g.First();
            return new ProgressDto(n.Id, n.Flag.ToString(), n.Comment, n.SharedWithParents, n.CreatedAt, n.Author);
        });
    }

    private async Task<List<(Guid SeriesId, AnnouncementDto Dto)>> AnnouncementsAsync(List<Guid> seriesIds, int take, CancellationToken ct)
        => (await (from a in db.Announcements
                   join u in db.Users on a.AuthorUserId equals u.Id into authors
                   from u in authors.DefaultIfEmpty()
                   where seriesIds.Contains(a.SeriesId)
                   orderby a.CreatedAt descending
                   select new { a.SeriesId, a.Id, a.Body, a.CreatedAt, Author = u != null ? u.Name : "The centre" })
                .Take(take).ToListAsync(ct))
            .Select(x => (x.SeriesId, new AnnouncementDto(x.Id, x.Body, x.CreatedAt, x.Author))).ToList();

    private async Task<HashSet<Guid>> LoggedSessionIdsAsync(List<Guid> sessionIds, CancellationToken ct)
        => (await db.LessonLogs.Where(l => sessionIds.Contains(l.SessionId)).Select(l => l.SessionId).ToListAsync(ct)).ToHashSet();

    private async Task NotifyClassParentsAsync(Guid seriesId, string type, string title, string body, CancellationToken ct)
    {
        var guardians = await (from e in db.Enrolments
                               join g in db.StudentGuardians on e.StudentId equals g.StudentId
                               where e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active
                               select g.UserId).Distinct().ToListAsync(ct);
        foreach (var userId in guardians)
            db.Notifications.Add(new Notification { UserId = userId, Type = type, Title = title, Body = body, CreatedAt = Now });
    }

    private static string? Validate(SaveHomeworkDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title)) return "Give the homework a title.";
        if (dto.Title.Length > 200) return "The title can be at most 200 characters.";
        if (dto.Instructions?.Length > 8000) return "Instructions can be at most 8000 characters.";
        return null;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Real PDFs start with "%PDF-" (checked on the bytes, not the file name or browser-supplied type).</summary>
    public static bool IsPdf(byte[] b) => b.Length >= 5 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46 && b[4] == 0x2D;

    public static string SafeFileName(string? name)
    {
        var n = Path.GetFileName(name ?? "");
        n = new string(n.Where(ch => !char.IsControl(ch) && ch is not ('"' or '\\' or '/' or ':' or '*' or '?' or '<' or '>' or '|')).ToArray()).Trim();
        if (n.Length == 0) n = "document";
        if (!n.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) n += ".pdf";
        return n.Length > 120 ? n[..116] + ".pdf" : n;
    }

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
