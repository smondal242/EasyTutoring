using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Builds the printable term report for one student in one class.
/// Who may ask: the owner, the class's teacher, or a parent of that student (who must have the student actively
/// enrolled in the class). Anyone else gets "not found". The report holds only what the family may see, so a
/// teacher prints exactly what the family would read: released scores and shared check-ins, never class averages.
/// </summary>
public sealed class ReportService(AppDbContext db, TenantContext tenant, TimeProvider clock, TeachingAccess access)
{
    public async Task<Res<TermReportDto>> TermReportAsync(Guid seriesId, Guid studentId, CancellationToken ct)
    {
        var series = await FindSeriesAsync(seriesId, studentId, ct);
        if (series is null) return Outcome.NotFound;

        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == studentId, ct);
        if (student is null) return Outcome.NotFound;
        var teacher = await db.Teachers.AsNoTracking().Where(t => t.Id == series.TeacherId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var centre = await db.Tenants.AsNoTracking().Where(t => t.Id == tenant.TenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var now = clock.GetUtcNow();

        var sessions = await db.ClassSessions.AsNoTracking()
            .Where(x => x.SeriesId == seriesId && x.Status == SessionStatus.Scheduled).Select(x => new { x.Id, x.StartsAt }).ToListAsync(ct);
        var sessionIds = sessions.Select(x => x.Id).ToList();
        var attendance = await db.Attendance.AsNoTracking()
            .Where(a => a.StudentId == studentId && sessionIds.Contains(a.SessionId)).Select(a => a.Status).ToListAsync(ct);
        var present = attendance.Count(a => a == AttendanceStatus.Present);
        var late = attendance.Count(a => a == AttendanceStatus.Late);
        var absent = attendance.Count(a => a == AttendanceStatus.Absent);

        var hw = await (from c in db.HomeworkCompletions.AsNoTracking()
                        join h in db.Homework on c.HomeworkId equals h.Id
                        where h.SeriesId == seriesId && c.StudentId == studentId
                        select c.Status).ToListAsync(ct);
        var done = hw.Count(s => s == HomeworkStatus.Done);
        var hwLate = hw.Count(s => s == HomeworkStatus.Late);
        var missing = hw.Count(s => s == HomeworkStatus.Missing);

        ReportCurriculumDto? curriculum = null;
        if (series.CurriculumId is { } cid)
        {
            var title = await db.Curricula.AsNoTracking().Where(c => c.Id == cid).Select(c => c.Title).FirstOrDefaultAsync(ct);
            var topics = await db.CurriculumTopics.AsNoTracking().Where(t => t.CurriculumId == cid).OrderBy(t => t.Position).ToListAsync(ct);
            var progress = await db.TopicProgress.AsNoTracking().Where(p => p.SeriesId == seriesId).ToDictionaryAsync(p => p.TopicId, p => p.Status, ct);
            var rows = topics.Select(t => new ReportTopicDto(t.Title, progress.TryGetValue(t.Id, out var st) ? st.ToString() : null)).ToList();
            if (title is not null)
                curriculum = new ReportCurriculumDto(title, rows.Count(r => r.Status == "Covered"), rows.Count(r => r.Status == "Partial"), rows.Count, rows);
        }

        var results = await (from r in db.AssessmentResults.AsNoTracking()
                             join a in db.Assessments on r.AssessmentId equals a.Id
                             where a.SeriesId == seriesId && a.SharedWithParents && r.StudentId == studentId
                             orderby a.Date, a.CreatedAt
                             select new { a.Title, a.Date, r.Score, a.MaxScore }).ToListAsync(ct);

        var checkIns = await (from n in db.ProgressNotes.AsNoTracking()
                              join u in db.Users on n.AuthorUserId equals u.Id into authors
                              from u in authors.DefaultIfEmpty()
                              where n.SeriesId == seriesId && n.StudentId == studentId && n.SharedWithParents
                              orderby n.CreatedAt descending
                              select new ProgressDto(n.Id, n.Flag.ToString(), n.Comment, n.SharedWithParents, n.CreatedAt, u != null ? u.Name : null))
            .Take(10).ToListAsync(ct);

        var subject = await db.Subjects.AsNoTracking().Where(x => x.Id == series.SubjectId).Select(x => x.Name).FirstOrDefaultAsync(ct) ?? "";
        return new Res<TermReportDto>(Outcome.Ok, new TermReportDto(centre, student.FirstName, student.YearLevel, series.Title, subject,
            teacher, series.StartDate, series.EndDate, sessions.Count(x => x.StartsAt <= now), sessions.Count, now,
            new ReportAttendanceDto(present, late, absent, ReportRules.AttendanceRate(present, late, absent)),
            new ReportHomeworkDto(done, hwLate, missing, ReportRules.HomeworkRate(done, hwLate, missing)),
            curriculum,
            results.Select(r => new ReportResultDto(r.Title, r.Date, r.Score, r.MaxScore, ReportRules.ScorePercent(r.Score, r.MaxScore))).ToList(),
            checkIns));
    }

    /// <summary>The active class if the caller may see this student's report in it; otherwise null.</summary>
    private async Task<ClassSeries?> FindSeriesAsync(Guid seriesId, Guid studentId, CancellationToken ct)
    {
        var enrolled = await db.Enrolments.AnyAsync(e => e.SeriesId == seriesId && e.StudentId == studentId && e.Status == EnrolmentStatus.Active, ct);
        if (!enrolled) return null;

        if (tenant.Role == Role.Parent)
        {
            if (tenant.UserId is not { } uid
                || !await db.StudentGuardians.AnyAsync(g => g.StudentId == studentId && g.UserId == uid, ct)) return null;
            return await db.ClassSeries.AsNoTracking().FirstOrDefaultAsync(s => s.Id == seriesId && s.Status == ClassStatus.Active, ct);
        }
        return await access.TeachableSeriesAsync(seriesId, ct);
    }
}
