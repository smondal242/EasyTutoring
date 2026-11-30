using System.Globalization;
using System.Text;
using System.Text.Json;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

public record FeeLineDto(Guid EnrolmentId, Guid StudentId, string StudentName, Guid ClassId, string ClassTitle, string PriceNote,
    int FeeCents, int PaidCents, int OutstandingCents, Guid? LastPaymentId);

/// <summary>Status: "paid" (nothing outstanding), "owing", or "none" (no classes, so no fees).</summary>
public record FamilyFeesDto(Guid UserId, string Name, string Email, string Status, int FeeCents, int PaidCents,
    int OutstandingCents, DateTimeOffset? LastRemindedAt, IReadOnlyList<FeeLineDto> Lines);

public record FeesSummaryDto(int TotalFeeCents, int TotalPaidCents, int TotalOutstandingCents, int FamiliesPaid, int FamiliesOwing,
    IReadOnlyList<FamilyFeesDto> Families);

public record EmailMessage(string To, string Subject, string Body);

/// <summary>
/// Owner-only fee tracking. Families pay the centre directly; the owner records what was received.
/// The fee for an active enrolment is the class's current fee; outstanding = fee - payments recorded for it.
/// </summary>
public sealed class FeeService(AppDbContext db, TenantContext tenant, TimeProvider clock)
{
    /// <summary>A family is reminded at most once in this window, so reminders stay gentle.</summary>
    public static readonly TimeSpan ReminderCooldown = TimeSpan.FromHours(24);
    private static readonly CultureInfo Au = CultureInfo.GetCultureInfo("en-AU");
    private DateTimeOffset Now => clock.GetUtcNow();

    public static string Money(int cents) => (cents / 100m).ToString(cents % 100 == 0 ? "C0" : "C2", Au);

    public async Task<FeesSummaryDto?> GetAsync(CancellationToken ct)
    {
        if (!tenant.IsOwner) return null;
        var families = await FamiliesAsync(null, ct);
        return new FeesSummaryDto(
            families.Sum(f => f.FeeCents), families.Sum(f => f.PaidCents), families.Sum(f => f.OutstandingCents),
            families.Count(f => f.Status == "paid"), families.Count(f => f.Status == "owing"),
            families.OrderBy(f => f.Status == "owing" ? 0 : f.Status == "paid" ? 1 : 2)
                .ThenByDescending(f => f.OutstandingCents).ThenBy(f => f.Name).ToList());
    }

    /// <summary>Records money received for an enrolment. Amount defaults to everything outstanding ("Mark as paid").</summary>
    public async Task<Result> RecordPaymentAsync(Guid enrolmentId, int? amountCents, string? note, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Lock the enrolment so two quick clicks cannot record the fee twice.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM enrolments WHERE id = {enrolmentId} FOR UPDATE", ct);
        var enrolment = await db.Enrolments.FirstOrDefaultAsync(e => e.Id == enrolmentId && e.Status == EnrolmentStatus.Active, ct);
        if (enrolment is null) return new(Outcome.NotFound);
        var series = await db.ClassSeries.FirstAsync(s => s.Id == enrolment.SeriesId, ct);
        var student = await db.Students.FirstAsync(s => s.Id == enrolment.StudentId, ct);

        var paid = await db.Payments.Where(p => p.EnrolmentId == enrolmentId).SumAsync(p => (int?)p.AmountCents, ct) ?? 0;
        var outstanding = Math.Max(0, series.PriceCents - paid);
        if (outstanding == 0) return new(Outcome.Conflict, Message: $"{student.FirstName}'s {series.Title} fee is already paid.");
        var amount = amountCents ?? outstanding;
        if (amount <= 0) return new(Outcome.Invalid, Message: "Enter an amount above zero.");
        if (amount > outstanding) return new(Outcome.Invalid, Message: $"Only {Money(outstanding)} is outstanding for this class.");

        var payment = new Payment
        {
            EnrolmentId = enrolmentId, AmountCents = amount, PaidAt = Now, RecordedByUserId = tenant.UserId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        };
        db.Payments.Add(payment);
        var left = outstanding - amount;
        await NotifyGuardiansAsync(student.Id, "payment_received", "Payment received",
            $"Thank you! We have recorded {Money(amount)} for {student.FirstName}'s {series.Title}." +
            (left > 0 ? $" {Money(left)} is still outstanding." : " This class is now fully paid."), ct);
        LogEvent("PaymentRecorded", new { payment.Id, enrolmentId, amount });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Outcome.Ok, payment.Id, left > 0
            ? $"{Money(amount)} recorded for {student.FirstName}. {Money(left)} still outstanding."
            : $"{student.FirstName}'s {series.Title} fee is marked as paid.");
    }

    /// <summary>Removes a payment recorded by mistake.</summary>
    public async Task<Result> UndoPaymentAsync(Guid paymentId, CancellationToken ct)
    {
        if (!tenant.IsOwner) return new(Outcome.Forbidden);
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null) return new(Outcome.NotFound);
        db.Payments.Remove(payment);
        LogEvent("PaymentUndone", new { payment.Id, payment.EnrolmentId, payment.AmountCents });
        await db.SaveChangesAsync(ct);
        return new(Outcome.Ok, paymentId, $"Payment of {Money(payment.AmountCents)} removed.");
    }

    /// <summary>
    /// Sends a friendly reminder to one parent listing each child, class and amount outstanding.
    /// Creates an in-app alert and returns the email for the caller to send.
    /// </summary>
    public async Task<(Result Result, EmailMessage? Email)> RemindAsync(Guid parentUserId, CancellationToken ct)
    {
        if (!tenant.IsOwner) return (new(Outcome.Forbidden), null);
        var family = (await FamiliesAsync(parentUserId, ct)).SingleOrDefault();
        if (family is null) return (new(Outcome.NotFound), null);
        var owing = family.Lines.Where(l => l.OutstandingCents > 0).ToList();
        if (owing.Count == 0) return (new(Outcome.Conflict, Message: $"{family.Name} has nothing outstanding."), null);
        if (family.LastRemindedAt is { } last && Now - last < ReminderCooldown)
        {
            var hours = Math.Max(1, (int)Math.Round((Now - last).TotalHours));
            return (new(Outcome.Conflict, Message:
                $"{family.Name} was reminded {hours} hour{(hours == 1 ? "" : "s")} ago. You can send another reminder after 24 hours."), null);
        }

        var centre = await db.Tenants.Where(t => t.Id == tenant.TenantId).Select(t => t.Name).FirstAsync(ct);
        var words = family.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var firstName = words.Length > 1 && words[0].TrimEnd('.').ToLowerInvariant() is "mr" or "mrs" or "ms" or "miss" or "mx" or "dr" or "prof"
            ? family.Name : words.FirstOrDefault() ?? family.Name;
        var items = owing.Select(l => l.PaidCents > 0
            ? $"{l.StudentName}, {l.ClassTitle}: {Money(l.OutstandingCents)} still to pay of {Money(l.FeeCents)} {l.PriceNote}"
            : $"{l.StudentName}, {l.ClassTitle}: {Money(l.OutstandingCents)} {l.PriceNote}").ToList();
        var total = Money(family.OutstandingCents);

        var alert = $"Just a gentle reminder that {total} is outstanding: {string.Join("; ", items)}. " +
                    "Please pay the centre directly. If you have already paid, thank you, and please ignore this.";
        db.Notifications.Add(new Notification
        {
            UserId = parentUserId, Type = "fee_reminder", Title = "Friendly fee reminder", Body = alert, CreatedAt = Now
        });

        var email = new StringBuilder()
            .AppendLine($"Hi {firstName},").AppendLine()
            .AppendLine($"Just a gentle reminder from {centre} that the following fees are outstanding:").AppendLine();
        foreach (var i in items) email.AppendLine($"  - {i}");
        email.AppendLine().AppendLine($"Total outstanding: {total}").AppendLine()
            .AppendLine("Please pay the centre directly. If you have already paid, thank you, and please ignore this message.")
            .AppendLine().AppendLine("Kind regards,").AppendLine(centre);

        LogEvent("FeeReminderSent", new { parentUserId, outstandingCents = family.OutstandingCents, classes = owing.Count });
        await db.SaveChangesAsync(ct);
        return (new(Outcome.Ok, parentUserId, $"Reminder sent to {family.Name} for {total}."),
            new EmailMessage(family.Email, $"Friendly fee reminder from {centre}", email.ToString()));
    }

    // ---- internals ----

    private async Task<List<FamilyFeesDto>> FamiliesAsync(Guid? onlyUserId, CancellationToken ct)
    {
        var tenantId = tenant.TenantId!.Value;
        var parents = await (from m in db.Memberships
                             join u in db.Users on m.UserId equals u.Id
                             where m.TenantId == tenantId && m.Role == Role.Parent && (onlyUserId == null || u.Id == onlyUserId)
                             select new { u.Id, u.Name, u.Email }).ToListAsync(ct);
        var parentIds = parents.Select(p => p.Id).ToList();

        var links = await db.StudentGuardians.AsNoTracking().Where(g => parentIds.Contains(g.UserId)).ToListAsync(ct);
        var studentIds = links.Select(l => l.StudentId).Distinct().ToList();
        var students = await db.Students.AsNoTracking().Where(s => studentIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var enrolments = await db.Enrolments.AsNoTracking()
            .Where(e => studentIds.Contains(e.StudentId) && e.Status == EnrolmentStatus.Active).ToListAsync(ct);
        var seriesIds = enrolments.Select(e => e.SeriesId).Distinct().ToList();
        var series = await db.ClassSeries.AsNoTracking().Where(s => seriesIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var enrolmentIds = enrolments.Select(e => e.Id).ToList();
        var payments = await db.Payments.AsNoTracking().Where(p => enrolmentIds.Contains(p.EnrolmentId)).ToListAsync(ct);
        var reminders = await db.Notifications.AsNoTracking()
            .Where(n => parentIds.Contains(n.UserId) && n.Type == "fee_reminder")
            .GroupBy(n => n.UserId).Select(g => new { g.Key, Last = g.Max(n => n.CreatedAt) })
            .ToDictionaryAsync(x => x.Key, x => (DateTimeOffset?)x.Last, ct);

        return parents.Select(p =>
        {
            var kids = links.Where(l => l.UserId == p.Id).Select(l => l.StudentId).ToHashSet();
            var lines = enrolments.Where(e => kids.Contains(e.StudentId) && series.ContainsKey(e.SeriesId))
                .Select(e =>
                {
                    var c = series[e.SeriesId];
                    var mine = payments.Where(x => x.EnrolmentId == e.Id).ToList();
                    var paid = mine.Sum(x => x.AmountCents);
                    return new FeeLineDto(e.Id, e.StudentId, students[e.StudentId].FirstName, c.Id, c.Title, c.PriceNote,
                        c.PriceCents, paid, Math.Max(0, c.PriceCents - paid),
                        mine.OrderByDescending(x => x.PaidAt).Select(x => (Guid?)x.Id).FirstOrDefault());
                })
                .OrderBy(l => l.StudentName).ThenBy(l => l.ClassTitle).ToList();
            var fee = lines.Sum(l => l.FeeCents);
            var outstanding = lines.Sum(l => l.OutstandingCents);
            var status = lines.Count == 0 ? "none" : outstanding > 0 ? "owing" : "paid";
            return new FamilyFeesDto(p.Id, p.Name, p.Email, status, fee, lines.Sum(l => l.PaidCents), outstanding,
                reminders.GetValueOrDefault(p.Id), lines);
        }).ToList();
    }

    private async Task NotifyGuardiansAsync(Guid studentId, string type, string title, string body, CancellationToken ct)
    {
        var guardianIds = await db.StudentGuardians.Where(g => g.StudentId == studentId).Select(g => g.UserId).ToListAsync(ct);
        foreach (var userId in guardianIds)
            db.Notifications.Add(new Notification { UserId = userId, Type = type, Title = title, Body = body, CreatedAt = Now });
    }

    private void LogEvent(string type, object payload)
        => db.DomainEvents.Add(new DomainEvent { Type = type, PayloadJson = JsonSerializer.Serialize(payload), OccurredAt = Now });
}
