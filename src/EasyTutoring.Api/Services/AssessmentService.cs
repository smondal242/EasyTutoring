using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Tests and scores for a class, entered by the class's teacher (or the owner; access follows <see cref="TeachingAccess"/>).
/// Scores stay private until the teacher releases the assessment, then each family sees only their own child's mark.
/// </summary>
public sealed class AssessmentService(AppDbContext db, TenantContext tenant, TimeProvider clock, TeachingAccess access)
{
    public const decimal MaxAllowedScore = 1000m;
    private DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Res<IReadOnlyList<AssessmentDto>>> ListAsync(Guid seriesId, CancellationToken ct)
    {
        if (await access.TeachableSeriesAsync(seriesId, ct) is null) return Outcome.NotFound;
        var assessments = await db.Assessments.AsNoTracking().Where(a => a.SeriesId == seriesId)
            .OrderByDescending(a => a.Date).ThenByDescending(a => a.CreatedAt).ToListAsync(ct);
        var ids = assessments.Select(a => a.Id).ToList();
        var results = await db.AssessmentResults.AsNoTracking().Where(r => ids.Contains(r.AssessmentId)).ToListAsync(ct);

        var rows = assessments.Select(a =>
        {
            var mine = results.Where(r => r.AssessmentId == a.Id).ToList();
            decimal? average = mine.Count == 0 ? null
                : Math.Round(mine.Average(r => ReportRules.ScorePercent(r.Score, a.MaxScore) ?? 0m), 1, MidpointRounding.AwayFromZero);
            return new AssessmentDto(a.Id, a.Title, a.Date, a.MaxScore, a.SharedWithParents,
                mine.Select(r => new ScoreDto(r.StudentId, r.Score)).ToList(), average);
        }).ToList();
        return new Res<IReadOnlyList<AssessmentDto>>(Outcome.Ok, rows);
    }

    public async Task<Res<Guid>> CreateAsync(Guid seriesId, SaveAssessmentDto dto, CancellationToken ct)
    {
        var series = await access.TeachableSeriesAsync(seriesId, ct);
        if (series is null) return Outcome.NotFound;
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);

        var a = new Assessment
        {
            SeriesId = seriesId, Title = dto.Title.Trim(), Date = dto.Date, MaxScore = Round(dto.MaxScore),
            SharedWithParents = dto.ShareWithParents, CreatedByUserId = tenant.UserId, CreatedAt = Now
        };
        db.Assessments.Add(a);
        LogEvent("AssessmentCreated", new { a.Id, seriesId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, a.Id, "Test added. Enter the scores when they are marked.");
    }

    public async Task<Result> UpdateAsync(Guid id, SaveAssessmentDto dto, CancellationToken ct)
    {
        var a = await db.Assessments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || await access.TeachableSeriesAsync(a.SeriesId, ct) is not { } series) return new(Outcome.NotFound);
        if (Validate(dto) is { } error) return new(Outcome.Invalid, Message: error);
        var max = Round(dto.MaxScore);
        if (await db.AssessmentResults.AnyAsync(r => r.AssessmentId == id && r.Score > max, ct))
            return new(Outcome.Invalid, Message: "A student already has a score above that maximum. Fix the score first.");

        var newlyShared = dto.ShareWithParents && !a.SharedWithParents;
        a.Title = dto.Title.Trim();
        a.Date = dto.Date;
        a.MaxScore = max;
        a.SharedWithParents = dto.ShareWithParents;
        if (newlyShared) await NotifyReleasedAsync(a, series, ct);
        LogEvent("AssessmentUpdated", new { a.Id, a.SeriesId, shared = a.SharedWithParents });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, newlyShared ? "Saved. Families can now see their child's result." : "Saved.");
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var a = await db.Assessments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || await access.TeachableSeriesAsync(a.SeriesId, ct) is null) return new(Outcome.NotFound);
        db.Assessments.Remove(a);   // its scores go with it (cascade)
        LogEvent("AssessmentDeleted", new { a.Id, a.SeriesId });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Test and its scores deleted.");
    }

    /// <summary>Sets (or clears, with a null score) each student's mark.</summary>
    public async Task<Result> SaveScoresAsync(Guid id, IReadOnlyList<ScoreMarkDto> marks, CancellationToken ct)
    {
        var a = await db.Assessments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || await access.TeachableSeriesAsync(a.SeriesId, ct) is not { } series) return new(Outcome.NotFound);
        if (marks.Count == 0) return new(Outcome.Invalid, Message: "Nothing to save.");
        if (marks.Any(m => m.Score is { } s && (s < 0 || s > a.MaxScore)))
            return new(Outcome.Invalid, Message: $"Scores must be between 0 and {a.MaxScore:0.##}.");

        var allowed = await db.Enrolments.Where(e => e.SeriesId == a.SeriesId && e.Status == EnrolmentStatus.Active)
            .Select(e => e.StudentId).ToListAsync(ct);
        var existing = await db.AssessmentResults.Where(r => r.AssessmentId == id).ToListAsync(ct);
        allowed.AddRange(existing.Select(r => r.StudentId));     // students who since left keep their score
        if (marks.Any(m => !allowed.Contains(m.StudentId)))
            return new(Outcome.Invalid, Message: "Only students in this class can be marked.");

        var newlyScored = new List<Guid>();
        foreach (var m in marks.GroupBy(m => m.StudentId).Select(g => g.Last()))
        {
            var row = existing.FirstOrDefault(r => r.StudentId == m.StudentId);
            if (m.Score is null) { if (row is not null) db.AssessmentResults.Remove(row); continue; }
            var score = Round(m.Score.Value);
            if (row is null)
            {
                db.AssessmentResults.Add(new AssessmentResult
                {
                    AssessmentId = id, StudentId = m.StudentId, Score = score, EnteredByUserId = tenant.UserId, UpdatedAt = Now
                });
                newlyScored.Add(m.StudentId);
            }
            else { row.Score = score; row.EnteredByUserId = tenant.UserId; row.UpdatedAt = Now; }
        }
        // Already released: tell the family about a result that has only just been entered (not about corrections).
        if (a.SharedWithParents && newlyScored.Count > 0) await NotifyReleasedAsync(a, series, newlyScored, ct);
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, id, "Scores saved.");
    }

    // ---------- internals ----------

    private static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string? Validate(SaveAssessmentDto dto)
    {
        var title = dto.Title?.Trim();
        if (string.IsNullOrEmpty(title)) return "Give the test a title.";
        if (title.Length > 120) return "The title can be at most 120 characters.";
        if (dto.MaxScore <= 0 || dto.MaxScore > MaxAllowedScore) return $"The maximum score must be more than 0 and at most {MaxAllowedScore:0}.";
        if (dto.Date == default) return "Choose the date of the test.";
        return null;
    }

    /// <summary>Tells the parents of students who have a score that the result is ready (no marks in the alert).</summary>
    private async Task NotifyReleasedAsync(Assessment a, ClassSeries series, CancellationToken ct)
    {
        var scored = await db.AssessmentResults.Where(r => r.AssessmentId == a.Id).Select(r => r.StudentId).ToListAsync(ct);
        await NotifyReleasedAsync(a, series, scored, ct);
    }

    private async Task NotifyReleasedAsync(Assessment a, ClassSeries series, IReadOnlyList<Guid> studentIds, CancellationToken ct)
    {
        var recipients = await (from g in db.StudentGuardians
                                join s in db.Students on g.StudentId equals s.Id
                                where studentIds.Contains(g.StudentId)
                                select new { g.UserId, s.FirstName }).ToListAsync(ct);
        foreach (var x in recipients)
            db.Notifications.Add(new Notification
            {
                UserId = x.UserId, Type = "result_released", Title = $"{x.FirstName}'s result in {series.Title}",
                Body = $"{a.Title}: {x.FirstName}'s result is ready. Open Homework & progress to see it.", CreatedAt = Now
            });
    }

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
