using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Day-to-day classroom tools for the class's teacher (and the owner): homework completion, per-student progress
/// flags, and announcements to every family in the class. Access follows <see cref="TeachingAccess"/>.
/// </summary>
public sealed class ClassroomService(AppDbContext db, TenantContext tenant, TimeProvider clock, TeachingAccess access)
{
    private DateTimeOffset Now => clock.GetUtcNow();

    // ---------- Homework completion grid ----------

    /// <summary>Sets (or clears, with a null status) whether each student handed the homework in.</summary>
    public async Task<Result> MarkCompletionAsync(Guid homeworkId, IReadOnlyList<CompletionMarkDto> marks, CancellationToken ct)
    {
        var hw = await db.Homework.FirstOrDefaultAsync(h => h.Id == homeworkId, ct);
        if (hw is null || await access.TeachableSeriesAsync(hw.SeriesId, ct) is null) return new(Outcome.NotFound);
        if (marks.Count == 0) return new(Outcome.Invalid, Message: "Nothing to save.");
        if (marks.Any(m => m.Status is { } st && !Enum.IsDefined(st))) return new(Outcome.Invalid, Message: "Unknown status.");

        var allowed = await db.Enrolments.Where(e => e.SeriesId == hw.SeriesId && e.Status == EnrolmentStatus.Active)
            .Select(e => e.StudentId).ToListAsync(ct);
        var existing = await db.HomeworkCompletions.Where(c => c.HomeworkId == homeworkId).ToListAsync(ct);
        allowed.AddRange(existing.Select(c => c.StudentId));     // students who since left keep their history
        if (marks.Any(m => !allowed.Contains(m.StudentId)))
            return new(Outcome.Invalid, Message: "Only students in this class can be marked.");

        foreach (var m in marks.GroupBy(m => m.StudentId).Select(g => g.Last()))
        {
            var row = existing.FirstOrDefault(c => c.StudentId == m.StudentId);
            if (m.Status is null) { if (row is not null) db.HomeworkCompletions.Remove(row); continue; }
            if (row is null)
                db.HomeworkCompletions.Add(new HomeworkCompletion
                {
                    HomeworkId = homeworkId, StudentId = m.StudentId, Status = m.Status.Value, MarkedByUserId = tenant.UserId, MarkedAt = Now
                });
            else { row.Status = m.Status.Value; row.MarkedByUserId = tenant.UserId; row.MarkedAt = Now; }
        }
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, homeworkId, "Saved.");
    }

    // ---------- Progress flags ----------

    /// <summary>
    /// Records a check-in for one student (kept as history). If shared, the student's parents get an alert.
    /// "Needs attention" is never sent without a comment, so parents always know why.
    /// </summary>
    public async Task<Res<Guid>> AddProgressAsync(Guid seriesId, Guid studentId, SaveProgressDto dto, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return Outcome.NotFound;
        if (!Enum.IsDefined(dto.Flag)) return new(Outcome.Invalid, Message: "Choose on track, needs attention or excelling.");
        var comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();
        if (comment?.Length > 2000) return new(Outcome.Invalid, Message: "The comment can be at most 2000 characters.");
        if (dto.ShareWithParents && dto.Flag == ProgressFlag.NeedsAttention && comment is null)
            return new(Outcome.Invalid, Message: "Add a comment before sharing \"needs attention\" with parents, so they know what to work on.");
        var student = await (from e in db.Enrolments
                             join s in db.Students on e.StudentId equals s.Id
                             where e.SeriesId == seriesId && e.StudentId == studentId && e.Status == EnrolmentStatus.Active
                             select s).FirstOrDefaultAsync(ct);
        if (student is null) return new(Outcome.NotFound, Message: "That student is not in this class.");

        var note = new ProgressNote
        {
            StudentId = studentId, SeriesId = seriesId, Flag = dto.Flag, Comment = comment,
            SharedWithParents = dto.ShareWithParents, AuthorUserId = tenant.UserId, CreatedAt = Now
        };
        db.ProgressNotes.Add(note);
        if (dto.ShareWithParents)
        {
            var label = dto.Flag switch
            {
                ProgressFlag.Excelling => "is excelling",
                ProgressFlag.NeedsAttention => "needs a little extra support",
                _ => "is on track",
            };
            var guardians = await db.StudentGuardians.Where(g => g.StudentId == studentId).Select(g => g.UserId).ToListAsync(ct);
            foreach (var userId in guardians)
                db.Notifications.Add(new Notification
                {
                    UserId = userId, Type = "progress_update", Title = $"{student.FirstName}'s progress in {series.Title}",
                    Body = $"{student.FirstName} {label}." + (comment is null ? "" : $" {comment}"), CreatedAt = Now
                });
        }
        LogEvent("ProgressFlagged", new { note.Id, seriesId, studentId, flag = dto.Flag.ToString(), shared = dto.ShareWithParents });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, note.Id, dto.ShareWithParents ? $"Saved and shared with {student.FirstName}'s parents." : "Saved (only teachers can see it).");
    }

    public async Task<Res<IReadOnlyList<ProgressDto>>> ProgressHistoryAsync(Guid seriesId, Guid studentId, CancellationToken ct)
    {
        if (await access.TeachableSeriesAsync(seriesId, ct) is null) return Outcome.NotFound;
        var rows = await (from n in db.ProgressNotes
                          join u in db.Users on n.AuthorUserId equals u.Id into authors
                          from u in authors.DefaultIfEmpty()
                          where n.SeriesId == seriesId && n.StudentId == studentId
                          orderby n.CreatedAt descending
                          select new ProgressDto(n.Id, n.Flag.ToString(), n.Comment, n.SharedWithParents, n.CreatedAt, u != null ? u.Name : null))
            .Take(50).ToListAsync(ct);
        return new Res<IReadOnlyList<ProgressDto>>(Outcome.Ok, rows);
    }

    // ---------- Announcements ----------

    public async Task<Res<Guid>> AnnounceAsync(Guid seriesId, string? body, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return Outcome.NotFound;
        var text = body?.Trim();
        if (string.IsNullOrEmpty(text)) return new(Outcome.Invalid, Message: "Write a message first.");
        if (text.Length > 2000) return new(Outcome.Invalid, Message: "Announcements can be at most 2000 characters.");

        var a = new Announcement { SeriesId = seriesId, Body = text, AuthorUserId = tenant.UserId, CreatedAt = Now };
        db.Announcements.Add(a);
        var guardians = await (from e in db.Enrolments
                               join g in db.StudentGuardians on e.StudentId equals g.StudentId
                               where e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active
                               select g.UserId).Distinct().ToListAsync(ct);
        foreach (var userId in guardians)
            db.Notifications.Add(new Notification
            {
                UserId = userId, Type = "announcement", Title = $"{series.Title}: message from the teacher", Body = text, CreatedAt = Now
            });
        LogEvent("AnnouncementPosted", new { a.Id, seriesId, families = guardians.Count });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, a.Id, guardians.Count == 0
            ? "Posted. No families are enrolled yet."
            : $"Sent to {guardians.Count} famil{(guardians.Count == 1 ? "y" : "ies")}.");
    }

    /// <summary>Removes it from the class page (alerts already delivered stay in parents' alert lists).</summary>
    public async Task<Result> DeleteAnnouncementAsync(Guid id, CancellationToken ct)
    {
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || await access.TeachableSeriesAsync(a.SeriesId, ct) is null) return new(Outcome.NotFound);
        db.Announcements.Remove(a);
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Announcement removed from the class page.");
    }

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
