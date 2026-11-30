using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

public enum Outcome { Ok, NotFound, Full, Conflict, SeatsAvailable, Expired, Forbidden, Invalid }

public sealed record Result(Outcome Outcome, Guid? Id = null, string? Message = null);

/// <summary>
/// Capacity-critical operations. Every mutation runs in a transaction that first takes a row lock on the
/// class series (SELECT ... FOR UPDATE), so concurrent requests for the same class are serialised and
/// capacity can never be exceeded. Seats held by outstanding waitlist offers are not given to walk-ins.
/// </summary>
public sealed class EnrolmentService(AppDbContext db, TenantContext tenant, TimeProvider clock)
{
    private DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>Formats an instant in the centre's time zone for messages shown to parents.</summary>
    private string Local(DateTimeOffset? instant)
    {
        if (instant is null) return "the deadline";
        var zone = NodaTime.DateTimeZoneProviders.Tzdb[tenant.TimeZoneId];
        var local = NodaTime.Instant.FromDateTimeOffset(instant.Value).InZone(zone).LocalDateTime;
        return local.ToString("ddd d MMM, h:mm tt", System.Globalization.CultureInfo.GetCultureInfo("en-AU"));
    }

    public async Task<Result> EnrolAsync(Guid seriesId, Guid studentId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var series = await LockSeriesAsync(seriesId, ct);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct);
        if (series is null || student is null) return new(Outcome.NotFound);

        if (await db.Enrolments.AnyAsync(e => e.SeriesId == seriesId && e.StudentId == studentId
                                              && e.Status == EnrolmentStatus.Active, ct))
            return new(Outcome.Conflict, Message: $"{student.FirstName} is already enrolled in this class.");

        // A held offer for this very student turns into an enrolment.
        var myOffer = await db.WaitlistEntries.FirstOrDefaultAsync(w => w.SeriesId == seriesId
            && w.StudentId == studentId && w.Status == WaitlistStatus.Offered, ct);
        if (myOffer is not null && SeatRules.CanAcceptOffer(myOffer, Now))
            return await AcceptCoreAsync(series, student, myOffer, tx, ct);

        var (enrolled, offers) = await CountsAsync(seriesId, ct);
        if (SeatRules.SeatsLeft(series.Capacity, enrolled, offers) <= 0)
            return new(Outcome.Full, Message: "This class is full. You can join the waitlist.");

        var enrolment = new Enrolment { SeriesId = seriesId, StudentId = studentId, EnrolledAt = Now };
        db.Enrolments.Add(enrolment);

        var waiting = await db.WaitlistEntries.Where(w => w.SeriesId == seriesId && w.StudentId == studentId
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)).ToListAsync(ct);
        foreach (var w in waiting) w.Status = WaitlistStatus.Removed;

        await NotifyGuardiansAsync(studentId, "enrolled", "Enrolment confirmed",
            $"{student.FirstName} is now enrolled in {series.Title}.", ct);
        LogEvent("EnrolmentCreated", new { enrolment.Id, seriesId, studentId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, enrolment.Id, "Enrolled.");
    }

    public async Task<Result> CancelEnrolmentAsync(Guid enrolmentId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var enrolment = await db.Enrolments.FirstOrDefaultAsync(e => e.Id == enrolmentId
                                                                    && e.Status == EnrolmentStatus.Active, ct);
        if (enrolment is null) return new(Outcome.NotFound);

        var series = await LockSeriesAsync(enrolment.SeriesId, ct);
        var student = await db.Students.FirstAsync(s => s.Id == enrolment.StudentId, ct);
        enrolment.Status = EnrolmentStatus.Cancelled;
        enrolment.CancelledAt = Now;

        await NotifyGuardiansAsync(student.Id, "cancelled", "Class cancelled",
            $"{student.FirstName} has been removed from {series!.Title}.", ct);
        LogEvent("EnrolmentCancelled", new { enrolment.Id, enrolment.SeriesId, enrolment.StudentId });
        await db.SaveChangesAsync(ct);

        await PromoteWaitlistAsync(series, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, enrolment.Id, "Cancelled.");
    }

    public async Task<Result> JoinWaitlistAsync(Guid seriesId, Guid studentId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var series = await LockSeriesAsync(seriesId, ct);
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId, ct);
        if (series is null || student is null) return new(Outcome.NotFound);

        if (await db.Enrolments.AnyAsync(e => e.SeriesId == seriesId && e.StudentId == studentId
                                              && e.Status == EnrolmentStatus.Active, ct))
            return new(Outcome.Conflict, Message: $"{student.FirstName} is already enrolled.");
        if (await db.WaitlistEntries.AnyAsync(w => w.SeriesId == seriesId && w.StudentId == studentId
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered), ct))
            return new(Outcome.Conflict, Message: $"{student.FirstName} is already on the waitlist.");

        var (enrolled, offers) = await CountsAsync(seriesId, ct);
        if (SeatRules.SeatsLeft(series.Capacity, enrolled, offers) > 0)
            return new(Outcome.SeatsAvailable, Message: "Seats are available, so you can enrol directly.");

        var entry = new WaitlistEntry { SeriesId = seriesId, StudentId = studentId, JoinedAt = Now };
        db.WaitlistEntries.Add(entry);
        await NotifyGuardiansAsync(studentId, "waitlist_joined", "Added to waitlist",
            $"{student.FirstName} is on the waitlist for {series.Title}. We will let you know if a seat opens.", ct);
        LogEvent("WaitlistJoined", new { entry.Id, seriesId, studentId });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, entry.Id, "Added to waitlist.");
    }

    public async Task<Result> AcceptOfferAsync(Guid waitlistId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var entry = await db.WaitlistEntries.FirstOrDefaultAsync(w => w.Id == waitlistId, ct);
        if (entry is null) return new(Outcome.NotFound);
        var series = await LockSeriesAsync(entry.SeriesId, ct);
        var student = await db.Students.FirstAsync(s => s.Id == entry.StudentId, ct);
        // Re-read under the lock: the expiry job may have changed it.
        await db.Entry(entry).ReloadAsync(ct);
        if (entry.Status != WaitlistStatus.Offered) return new(Outcome.Conflict, Message: "This offer is no longer available.");
        if (!SeatRules.CanAcceptOffer(entry, Now)) return new(Outcome.Expired, Message: "This offer has expired.");
        return await AcceptCoreAsync(series!, student, entry, tx, ct);
    }

    public async Task<Result> LeaveWaitlistAsync(Guid waitlistId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var entry = await db.WaitlistEntries.FirstOrDefaultAsync(w => w.Id == waitlistId
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered), ct);
        if (entry is null) return new(Outcome.NotFound);

        var series = await LockSeriesAsync(entry.SeriesId, ct);
        await db.Entry(entry).ReloadAsync(ct);
        if (entry.Status is not (WaitlistStatus.Waiting or WaitlistStatus.Offered)) return new(Outcome.NotFound);
        var wasOffered = entry.Status == WaitlistStatus.Offered;
        entry.Status = WaitlistStatus.Removed;
        LogEvent("WaitlistLeft", new { entry.Id, entry.SeriesId, entry.StudentId });
        await db.SaveChangesAsync(ct);

        if (wasOffered)
        {
            await PromoteWaitlistAsync(series!, ct);
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, entry.Id);
    }

    /// <summary>Called by the background job (per tenant): expire stale offers and pass seats on.</summary>
    public async Task<int> ExpireOffersAsync(CancellationToken ct)
    {
        var now = Now;
        var seriesIds = await db.WaitlistEntries
            .Where(w => w.Status == WaitlistStatus.Offered && w.OfferExpiresAt <= now)
            .Select(w => w.SeriesId).Distinct().ToListAsync(ct);

        var expired = 0;
        foreach (var seriesId in seriesIds)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var series = await LockSeriesAsync(seriesId, ct);
            var stale = await db.WaitlistEntries.Where(w => w.SeriesId == seriesId
                && w.Status == WaitlistStatus.Offered && w.OfferExpiresAt <= now).ToListAsync(ct);
            foreach (var w in stale)
            {
                w.Status = WaitlistStatus.Expired;
                var student = await db.Students.FirstAsync(s => s.Id == w.StudentId, ct);
                await NotifyGuardiansAsync(w.StudentId, "offer_expired", "Offer expired",
                    $"The seat offered to {student.FirstName} in {series?.Title} expired.", ct);
                LogEvent("WaitlistOfferExpired", new { w.Id, w.SeriesId, w.StudentId });
                expired++;
            }
            await db.SaveChangesAsync(ct);
            if (series is not null) { await PromoteWaitlistAsync(series, ct); await db.SaveChangesAsync(ct); }
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
        return expired;
    }

    // ---- internals ----

    private async Task<Result> AcceptCoreAsync(ClassSeries series, Student student, WaitlistEntry entry,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, CancellationToken ct)
    {
        entry.Status = WaitlistStatus.Accepted;
        var enrolment = new Enrolment { SeriesId = series.Id, StudentId = student.Id, EnrolledAt = Now };
        db.Enrolments.Add(enrolment);
        await NotifyGuardiansAsync(student.Id, "enrolled", "Enrolment confirmed",
            $"{student.FirstName} is now enrolled in {series.Title}.", ct);
        LogEvent("WaitlistOfferAccepted", new { entry.Id, seriesId = series.Id, studentId = student.Id });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, enrolment.Id, "Enrolled.");
    }

    /// <summary>Offers free seats (FIFO) to waiting families. Call inside the series lock.</summary>
    public async Task PromoteWaitlistAsync(ClassSeries series, CancellationToken ct)
    {
        var (enrolled, offers) = await CountsAsync(series.Id, ct);
        var free = SeatRules.SeatsLeft(series.Capacity, enrolled, offers);
        if (free <= 0) return;

        var waiting = await db.WaitlistEntries
            .Where(w => w.SeriesId == series.Id && w.Status == WaitlistStatus.Waiting).ToListAsync(ct);
        while (free > 0 && SeatRules.NextToOffer(waiting) is { } next)
        {
            SeatRules.MakeOffer(next, Now);
            waiting.Remove(next);
            free--;
            var student = await db.Students.FirstAsync(s => s.Id == next.StudentId, ct);
            await NotifyGuardiansAsync(student.Id, "seat_offered", "A seat is available!",
                $"A seat opened in {series.Title} for {student.FirstName}. Accept before " +
                $"{Local(next.OfferExpiresAt)} or it passes to the next family.", ct);
            LogEvent("WaitlistOfferMade", new { next.Id, seriesId = series.Id, studentId = student.Id });
        }
    }

    private async Task<ClassSeries?> LockSeriesAsync(Guid seriesId, CancellationToken ct)
    {
        // Serialises all capacity changes for this class. Must be inside a transaction.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM class_series WHERE id = {seriesId} FOR UPDATE", ct);
        return await db.ClassSeries.FirstOrDefaultAsync(s => s.Id == seriesId && s.Status == ClassStatus.Active, ct);
    }

    private async Task<(int Enrolled, int Offers)> CountsAsync(Guid seriesId, CancellationToken ct)
    {
        var now = Now;
        var enrolled = await db.Enrolments.CountAsync(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active, ct);
        var offers = await db.WaitlistEntries.CountAsync(w => w.SeriesId == seriesId
            && w.Status == WaitlistStatus.Offered && w.OfferExpiresAt > now, ct);
        return (enrolled, offers);
    }

    private async Task NotifyGuardiansAsync(Guid studentId, string type, string title, string body, CancellationToken ct)
    {
        var guardianIds = await db.StudentGuardians.Where(g => g.StudentId == studentId)
            .Select(g => g.UserId).ToListAsync(ct);
        foreach (var userId in guardianIds)
            db.Notifications.Add(new Notification { UserId = userId, Type = type, Title = title, Body = body, CreatedAt = Now });
    }

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
