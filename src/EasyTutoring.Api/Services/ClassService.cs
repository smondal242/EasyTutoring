using System.Globalization;
using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>Validated input for creating or editing a class (times already parsed).</summary>
public sealed record ClassInput(
    string Title, Guid SubjectId, int YearLevel, string? Description, Guid TeacherId, int Capacity, int PriceCents, string? PriceNote,
    DayOfWeek DayOfWeek, TimeOnly StartTime, int DurationMinutes, DateOnly StartDate, DateOnly EndDate, Guid? RoomId);

/// <summary>
/// Owner-only class management: edit (schedule, teacher, capacity, fee, details) and delete.
/// Every change runs under the same series row lock as enrolments, so it cannot race with bookings.
/// Families with a place, an offer or a waitlist spot are notified of changes that affect them.
/// </summary>
public sealed class ClassService(AppDbContext db, TenantContext tenant, TimeProvider clock, EnrolmentService enrolments, VenueService venues,
    SubjectService subjects)
{
    private DateTimeOffset Now => clock.GetUtcNow();
    private static readonly CultureInfo Au = CultureInfo.GetCultureInfo("en-AU");

    public async Task<Result> UpdateAsync(Guid seriesId, ClassInput input, string? note, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var series = await LockSeriesAsync(seriesId, ct);
        if (series is null) return new(Outcome.NotFound);

        var newTeacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == input.TeacherId, ct);
        if (newTeacher is null) return new(Outcome.Invalid, Message: "Choose a teacher.");

        if (await subjects.CheckClassSubjectAsync(input.SubjectId, series, ct) is { } subjectProblem) return subjectProblem;
        if (await venues.CheckClassRoomAsync(input.RoomId, input.DayOfWeek, input.StartTime, input.DurationMinutes,
                input.StartDate, input.EndDate, series, ct) is { } roomProblem) return roomProblem;

        var now = Now;
        var enrolled = await db.Enrolments.CountAsync(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active, ct);
        var offers = await db.WaitlistEntries.CountAsync(w => w.SeriesId == seriesId
            && w.Status == WaitlistStatus.Offered && w.OfferExpiresAt > now, ct);
        if (input.Capacity < enrolled + offers)
            return new(Outcome.Conflict, Message: offers == 0
                ? $"{enrolled} students are enrolled, so the class needs at least {enrolled} seats."
                : $"{enrolled} students are enrolled and {offers} seat offers are open, so the class needs at least {enrolled + offers} seats.");

        // Describe what changed, in words parents understand.
        var changes = new List<string>();
        var oldTeacherName = await db.Teachers.Where(t => t.Id == series.TeacherId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? "";
        var oldTitle = series.Title;
        var scheduleChanged = series.DayOfWeek != input.DayOfWeek || series.StartTime != input.StartTime
                              || series.DurationMinutes != input.DurationMinutes;
        var datesChanged = series.StartDate != input.StartDate || series.EndDate != input.EndDate;

        if (series.Title != input.Title) changes.Add($"New name: {input.Title}.");
        if (series.YearLevel != input.YearLevel) changes.Add($"New year level: {YearRules.Label(input.YearLevel)}.");
        if (series.SubjectId != input.SubjectId)
        {
            var names = await db.LoadSubjectNamesAsync(ct);
            changes.Add($"New subject: {names.GetValueOrDefault(input.SubjectId, "")}.");
        }
        if (scheduleChanged)
            changes.Add($"New time: {Slot(input.DayOfWeek, input.StartTime, input.DurationMinutes)} " +
                        $"(was {Slot(series.DayOfWeek, series.StartTime, series.DurationMinutes)}).");
        if (datesChanged)
            changes.Add($"New dates: {input.StartDate.ToString("d MMM yyyy", Au)} to {input.EndDate.ToString("d MMM yyyy", Au)}.");
        if (series.TeacherId != input.TeacherId) changes.Add($"New teacher: {newTeacher.Name} (was {oldTeacherName}).");
        if (series.RoomId != input.RoomId)
        {
            var rooms = await db.LoadRoomInfoAsync(ct);
            changes.Add(input.RoomId is { } rid && rooms.TryGetValue(rid, out var where) ? $"New room: {where.Sentence}." : "Room: no longer set.");
        }
        var priceNote = string.IsNullOrWhiteSpace(input.PriceNote) ? "per term" : input.PriceNote.Trim();
        if (series.PriceCents != input.PriceCents || series.PriceNote != priceNote)
            changes.Add($"New fee: {(input.PriceCents / 100m).ToString("C", Au)} {priceNote}.");

        var capacityGrew = input.Capacity > series.Capacity;
        series.Title = input.Title;
        series.SubjectId = input.SubjectId;
        series.YearLevel = input.YearLevel;
        series.Description = input.Description;
        series.TeacherId = input.TeacherId;
        series.Capacity = input.Capacity;
        series.PriceCents = input.PriceCents;
        series.PriceNote = priceNote;
        series.DayOfWeek = input.DayOfWeek;
        series.StartTime = input.StartTime;
        series.DurationMinutes = input.DurationMinutes;
        series.StartDate = input.StartDate;
        series.EndDate = input.EndDate;
        series.RoomId = input.RoomId;

        // Sessions that already happened stay as history; upcoming ones are rebuilt from the new schedule.
        if (scheduleChanged || datesChanged) await RegenerateUpcomingSessionsAsync(series, now, ct);

        var notified = 0;
        if (changes.Count > 0 || !string.IsNullOrWhiteSpace(note))
        {
            var body = changes.Count > 0 ? string.Join(" ", changes) : "Details of this class have been updated.";
            if (!string.IsNullOrWhiteSpace(note)) body += $" Message from the centre: {note.Trim()}";
            notified = await NotifyFamiliesAsync(seriesId, "class_updated", $"{oldTitle} has changed", body, ct);
        }
        LogEvent("ClassUpdated", new { id = seriesId, changes });
        await db.SaveChangesAsync(ct);

        if (capacityGrew)
        {
            await enrolments.PromoteWaitlistAsync(series, ct);   // new seats go to waiting families first (FIFO)
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, seriesId, notified == 0 ? "Saved." : $"Saved. {Families(notified)} notified.");
    }

    /// <summary>
    /// Deletes a class for families: cancels every place, offer and waitlist spot, cancels upcoming sessions and
    /// hides the class. Rows are kept (status changes, not hard deletes) so history and analytics stay intact.
    /// </summary>
    public async Task<Result> DeleteAsync(Guid seriesId, string? note, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var series = await LockSeriesAsync(seriesId, ct);
        if (series is null) return new(Outcome.NotFound);

        var now = Now;
        var body = $"{series.Title} ({Slot(series.DayOfWeek, series.StartTime, series.DurationMinutes)}) has been cancelled by the centre. " +
                   "Your child's place or waitlist spot has been released.";
        if (!string.IsNullOrWhiteSpace(note)) body += $" Message from the centre: {note.Trim()}";
        var notified = await NotifyFamiliesAsync(seriesId, "class_deleted", $"{series.Title} is cancelled", body, ct);

        var active = await db.Enrolments.Where(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active).ToListAsync(ct);
        foreach (var e in active) { e.Status = EnrolmentStatus.Cancelled; e.CancelledAt = now; }
        var waits = await db.WaitlistEntries.Where(w => w.SeriesId == seriesId
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)).ToListAsync(ct);
        foreach (var w in waits) w.Status = WaitlistStatus.Removed;
        var upcoming = await db.ClassSessions.Where(s => s.SeriesId == seriesId && s.StartsAt >= now
            && s.Status == SessionStatus.Scheduled).ToListAsync(ct);
        foreach (var s in upcoming) s.Status = SessionStatus.Cancelled;
        series.Status = ClassStatus.Archived;

        LogEvent("ClassDeleted", new { id = seriesId, enrolmentsCancelled = active.Count, waitlistRemoved = waits.Count });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, seriesId, notified == 0 ? "Class deleted." : $"Class deleted. {Families(notified)} notified.");
    }

    private async Task RegenerateUpcomingSessionsAsync(ClassSeries series, DateTimeOffset now, CancellationToken ct)
    {
        await db.ClassSessions.Where(s => s.SeriesId == series.Id && s.StartsAt >= now).ExecuteDeleteAsync(ct);
        var zone = NodaTime.DateTimeZoneProviders.Tzdb[tenant.TimeZoneId];
        var ld = NodaTime.Instant.FromDateTimeOffset(now).InZone(zone).Date;
        var today = new DateOnly(ld.Year, ld.Month, ld.Day);
        var from = series.StartDate > today ? series.StartDate : today;
        if (from > series.EndDate) return;
        foreach (var (s, e) in SessionGenerator.Generate(series.DayOfWeek, series.StartTime, series.DurationMinutes,
                     from, series.EndDate, tenant.TimeZoneId))
            if (s >= now) db.ClassSessions.Add(new ClassSession { SeriesId = series.Id, StartsAt = s, EndsAt = e });
    }

    /// <summary>One notification per guardian of every student enrolled, offered a seat, or waiting in this class.</summary>
    private async Task<int> NotifyFamiliesAsync(Guid seriesId, string type, string title, string body, CancellationToken ct)
    {
        var studentIds = await db.Enrolments.Where(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active)
            .Select(e => e.StudentId)
            .Union(db.WaitlistEntries.Where(w => w.SeriesId == seriesId
                && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)).Select(w => w.StudentId))
            .ToListAsync(ct);
        var guardians = await db.StudentGuardians.Where(g => studentIds.Contains(g.StudentId))
            .Select(g => g.UserId).Distinct().ToListAsync(ct);
        foreach (var userId in guardians)
            db.Notifications.Add(new Notification { UserId = userId, Type = type, Title = title, Body = body, CreatedAt = Now });
        return guardians.Count;
    }

    private static string Families(int n) => n == 1 ? "1 family was" : $"{n} families were";

    private async Task<ClassSeries?> LockSeriesAsync(Guid seriesId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM class_series WHERE id = {seriesId} FOR UPDATE", ct);
        return await db.ClassSeries.FirstOrDefaultAsync(s => s.Id == seriesId && s.Status == ClassStatus.Active, ct);
    }

    private static string Slot(DayOfWeek day, TimeOnly start, int minutes)
        => $"{day}s {start.ToString("h:mm tt", Au).ToLowerInvariant()}, {minutes} min";

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
