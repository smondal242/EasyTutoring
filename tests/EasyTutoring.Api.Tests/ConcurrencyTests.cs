using System.Diagnostics;
using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace EasyTutoring.Api.Tests;

/// <summary>
/// Many people acting at the same moment against real Postgres (row locks, unique indexes, RLS all live).
/// These check correctness under contention, not speed: capacity is never exceeded, double clicks record one thing,
/// seats held for the waitlist are never lost or given to walk-ins, and nothing fails with an unhandled error.
/// </summary>
[Collection("db")]
public class ConcurrencyTests(DbFixture fx, ITestOutputHelper output)
{
    private sealed record Arranged(Guid SeriesId, List<Guid> StudentIds);

    /// <summary>A fresh class in tenant A with N students (all with the same guardian, like the other service tests).</summary>
    private async Task<Arranged> Arrange(int capacity, int students, int priceCents = 0)
    {
        fx.Clock.Now = DateTimeOffset.UtcNow;
        await using var owner = fx.OwnerDb();
        var teacher = await owner.Teachers.IgnoreQueryFilters().FirstAsync(t => t.TenantId == fx.TenantA);
        var guardian = await (from m in owner.Memberships
                              where m.TenantId == fx.TenantA && m.Role == Role.Parent
                              select m.UserId).FirstAsync();
        var series = new ClassSeries
        {
            TenantId = fx.TenantA, Title = $"Load {Guid.NewGuid():N}"[..20], SubjectId = await fx.SubjectIdAsync(fx.TenantA), YearLevel = 5,
            TeacherId = teacher.Id, Capacity = capacity, PriceCents = priceCents, DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(15, 0), StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 1)
        };
        owner.ClassSeries.Add(series);
        var ids = new List<Guid>();
        for (var i = 0; i < students; i++)
        {
            var s = new Student { TenantId = fx.TenantA, FirstName = $"Load{i}" };
            owner.Students.Add(s);
            owner.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = s.Id, UserId = guardian });
            ids.Add(s.Id);
        }
        await owner.SaveChangesAsync();
        return new(series.Id, ids);
    }

    private async Task<T> AsOwner<T, TService>(Func<TService, Task<T>> action) where TService : notnull
    {
        await using var scope = fx.Scope(fx.TenantA, role: Role.Owner);
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task<Result> Enrolment(Func<EnrolmentService, Task<Result>> action) => AsOwner(action);

    /// <summary>
    /// Starts every piece of work at the same instant (a start gate), with at most <paramref name="maxInFlight"/> running
    /// at once so the test stays inside Postgres' default 100 connections. Errors are collected, not thrown, so a test can
    /// report how many calls failed and why.
    /// </summary>
    private static async Task<(List<T> Results, List<Exception> Errors, TimeSpan Elapsed)> Storm<T>(
        IReadOnlyList<Func<Task<T>>> work, int maxInFlight)
    {
        using var gate = new SemaphoreSlim(maxInFlight);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var results = new List<T>(); var errors = new List<Exception>(); var sync = new object();
        var tasks = work.Select(async w =>
        {
            await start.Task;
            await gate.WaitAsync();
            try
            {
                var r = await Task.Run(w);
                lock (sync) results.Add(r);
            }
            catch (Exception ex) { lock (sync) errors.Add(ex); }
            finally { gate.Release(); }
        }).ToList();
        var clock = Stopwatch.StartNew();
        start.SetResult();
        await Task.WhenAll(tasks);
        return (results, errors, clock.Elapsed);
    }

    private static string Describe(List<Exception> errors)
        => string.Join(Environment.NewLine, errors.GroupBy(e => e.GetType().Name + ": " + e.Message.Split('\n')[0])
            .Select(g => $"{g.Count()} x {g.Key}"));

    private async Task<(int Active, int LiveOffers, int Waiting)> Seats(Guid seriesId)
    {
        await using var owner = fx.OwnerDb();
        var now = fx.Clock.GetUtcNow();
        return (
            await owner.Enrolments.IgnoreQueryFilters().CountAsync(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active),
            await owner.WaitlistEntries.IgnoreQueryFilters().CountAsync(w => w.SeriesId == seriesId && w.Status == WaitlistStatus.Offered && w.OfferExpiresAt > now),
            await owner.WaitlistEntries.IgnoreQueryFilters().CountAsync(w => w.SeriesId == seriesId && w.Status == WaitlistStatus.Waiting));
    }

    [SkippableFact]
    public async Task A_storm_of_1000_enrolments_fills_exactly_the_seats_and_the_rest_can_join_the_waitlist()
    {
        fx.RequireDocker();
        const int capacity = 20, families = 1000;
        var a = await Arrange(capacity, families);

        // Enrolment night: 1000 families press "Enrol" on the same class at once.
        var enrol = await Storm(a.StudentIds.Select(id => (Func<Task<Result>>)(() =>
            Enrolment(s => s.EnrolAsync(a.SeriesId, id, CancellationToken.None)))).ToList(), maxInFlight: 40);
        output.WriteLine($"1000 enrolments: {enrol.Elapsed.TotalSeconds:0.0}s, {families / enrol.Elapsed.TotalSeconds:0} per second");

        Assert.True(enrol.Errors.Count == 0, Describe(enrol.Errors));
        Assert.Equal(capacity, enrol.Results.Count(r => r.Outcome == Outcome.Ok));
        Assert.Equal(families - capacity, enrol.Results.Count(r => r.Outcome == Outcome.Full));

        // Everyone who missed out joins the waitlist at the same moment.
        var missed = a.StudentIds.Except(await ActiveStudents(a.SeriesId)).ToList();
        var join = await Storm(missed.Select(id => (Func<Task<Result>>)(() =>
            Enrolment(s => s.JoinWaitlistAsync(a.SeriesId, id, CancellationToken.None)))).ToList(), maxInFlight: 40);
        output.WriteLine($"{missed.Count} waitlist joins: {join.Elapsed.TotalSeconds:0.0}s");

        Assert.True(join.Errors.Count == 0, Describe(join.Errors));
        Assert.All(join.Results, r => Assert.Equal(Outcome.Ok, r.Outcome));
        Assert.Equal((capacity, 0, families - capacity), await Seats(a.SeriesId));
    }

    private async Task<List<Guid>> ActiveStudents(Guid seriesId)
    {
        await using var owner = fx.OwnerDb();
        return await owner.Enrolments.IgnoreQueryFilters()
            .Where(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active).Select(e => e.StudentId).ToListAsync();
    }

    [SkippableFact]
    public async Task Double_clicks_record_one_enrolment_and_one_payment()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 5, students: 1, priceCents: 42000);
        var kid = a.StudentIds[0];

        // A parent taps "Enrol" ten times in a second (two tabs, a slow phone, an impatient thumb).
        var enrol = await Storm(Enumerable.Range(0, 10).Select(_ => (Func<Task<Result>>)(() =>
            Enrolment(s => s.EnrolAsync(a.SeriesId, kid, CancellationToken.None)))).ToList(), maxInFlight: 10);
        Assert.True(enrol.Errors.Count == 0, Describe(enrol.Errors));
        Assert.Equal(1, enrol.Results.Count(r => r.Outcome == Outcome.Ok));
        Assert.Equal(9, enrol.Results.Count(r => r.Outcome == Outcome.Conflict));
        var enrolmentId = enrol.Results.Single(r => r.Outcome == Outcome.Ok).Id!.Value;

        // The owner double-clicks "Mark paid" (and a colleague does too).
        var pay = await Storm(Enumerable.Range(0, 10).Select(_ => (Func<Task<Result>>)(() =>
            AsOwner<Result, FeeService>(s => s.RecordPaymentAsync(enrolmentId, null, null, CancellationToken.None)))).ToList(), maxInFlight: 10);
        Assert.True(pay.Errors.Count == 0, Describe(pay.Errors));
        Assert.Equal(1, pay.Results.Count(r => r.Outcome == Outcome.Ok));
        Assert.Equal(9, pay.Results.Count(r => r.Outcome == Outcome.Conflict));

        await using var owner = fx.OwnerDb();
        var payments = await owner.Payments.IgnoreQueryFilters().Where(p => p.EnrolmentId == enrolmentId).ToListAsync();
        Assert.Single(payments);
        Assert.Equal(42000, payments[0].AmountCents);
    }

    [SkippableFact]
    public async Task A_busy_waitlist_never_overbooks_loses_a_seat_or_lets_a_walk_in_jump_the_queue()
    {
        fx.RequireDocker();
        const int capacity = 5;
        var a = await Arrange(capacity, students: capacity + 25 + 10);
        var enrolled = a.StudentIds.Take(capacity).ToList();
        var waiters = a.StudentIds.Skip(capacity).Take(25).ToList();
        var walkIns = a.StudentIds.Skip(capacity + 25).ToList();

        // A full class with a queue of 25.
        var enrolmentIds = new List<Guid>(); var entryIds = new Dictionary<Guid, Guid>();
        await using (var owner = fx.OwnerDb())
        {
            foreach (var id in enrolled)
            {
                var e = new Enrolment { TenantId = fx.TenantA, SeriesId = a.SeriesId, StudentId = id };
                owner.Enrolments.Add(e); enrolmentIds.Add(e.Id);
            }
            var joined = fx.Clock.GetUtcNow().AddHours(-1);
            foreach (var (id, i) in waiters.Select((id, i) => (id, i)))
            {
                var w = new WaitlistEntry { TenantId = fx.TenantA, SeriesId = a.SeriesId, StudentId = id, JoinedAt = joined.AddSeconds(i) };
                owner.WaitlistEntries.Add(w); entryIds[id] = w.Id;
            }
            await owner.SaveChangesAsync();
        }
        var leavers = waiters.Take(3).ToHashSet();          // the first three in the queue change their minds
        var deadline = DateTime.UtcNow.AddSeconds(20);
        var work = new List<Func<Task<string>>>();

        // Everyone enrolled cancels at once: each seat is offered to the queue inside the same lock.
        work.AddRange(enrolmentIds.Select(id => (Func<Task<string>>)(async () =>
            "cancel:" + (await Enrolment(s => s.CancelEnrolmentAsync(id, CancellationToken.None))).Outcome)));
        // Three families leave the queue, possibly while holding an offer (the seat passes on).
        work.AddRange(leavers.Select(id => (Func<Task<string>>)(async () =>
            "leave:" + (await Enrolment(s => s.LeaveWaitlistAsync(entryIds[id], CancellationToken.None))).Outcome)));
        // The rest keep checking for an offer and accept it as soon as it appears.
        work.AddRange(waiters.Where(id => !leavers.Contains(id)).Select(id => (Func<Task<string>>)(async () =>
        {
            while (DateTime.UtcNow < deadline)
            {
                await using var owner = fx.OwnerDb();
                var status = await owner.WaitlistEntries.IgnoreQueryFilters().Where(w => w.Id == entryIds[id]).Select(w => w.Status).SingleAsync();
                if (status == WaitlistStatus.Offered)
                    return "accept:" + (await Enrolment(s => s.AcceptOfferAsync(entryIds[id], CancellationToken.None))).Outcome;
                if (status != WaitlistStatus.Waiting) return "accept:" + status;
                if (await SeatsSettled(a.SeriesId, enrolled, capacity)) return "accept:never-offered";
                await Task.Delay(25);
            }
            return "accept:timeout";
        })));
        // Walk-ins try to take a seat that is being held for the queue.
        work.AddRange(walkIns.Select(id => (Func<Task<string>>)(async () =>
            "walkin:" + (await Enrolment(s => s.EnrolAsync(a.SeriesId, id, CancellationToken.None))).Outcome)));
        // The background expiry job runs at the same time (nothing has expired; it must not disturb anything).
        work.AddRange(Enumerable.Range(0, 5).Select(_ => (Func<Task<string>>)(async () =>
            "expire:" + await AsOwner<int, EnrolmentService>(s => s.ExpireOffersAsync(CancellationToken.None)))));

        var run = await Storm(work, maxInFlight: 50);
        foreach (var g in run.Results.GroupBy(r => r).OrderBy(g => g.Key)) output.WriteLine($"{g.Key}: {g.Count()}");

        Assert.True(run.Errors.Count == 0, Describe(run.Errors));
        Assert.Equal(capacity, run.Results.Count(r => r == "cancel:Ok"));
        Assert.All(run.Results.Where(r => r.StartsWith("walkin:")), r => Assert.Equal("walkin:Full", r));
        Assert.DoesNotContain("accept:timeout", run.Results);

        var (active, offers, _) = await Seats(a.SeriesId);
        Assert.True(active <= capacity, $"Overbooked: {active} enrolled in a class of {capacity}");
        Assert.Equal(capacity, active + offers);          // every seat is either taken or held for the queue

        await using var check = fx.OwnerDb();
        var activeIds = await check.Enrolments.IgnoreQueryFilters()
            .Where(e => e.SeriesId == a.SeriesId && e.Status == EnrolmentStatus.Active).Select(e => e.StudentId).ToListAsync();
        Assert.Equal(activeIds.Count, activeIds.Distinct().Count());
        Assert.DoesNotContain(activeIds, id => enrolled.Contains(id) || walkIns.Contains(id) || leavers.Contains(id));
        var stillQueued = await check.WaitlistEntries.IgnoreQueryFilters()
            .Where(w => w.SeriesId == a.SeriesId && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered))
            .Select(w => w.StudentId).ToListAsync();
        Assert.Empty(stillQueued.Intersect(activeIds));
    }

    /// <summary>
    /// True once the original families have all cancelled and every seat has been taken again from the queue:
    /// nothing more will be offered, so a family still waiting can stop checking.
    /// </summary>
    private async Task<bool> SeatsSettled(Guid seriesId, IReadOnlyCollection<Guid> originallyEnrolled, int capacity)
    {
        await using var owner = fx.OwnerDb();
        var active = await owner.Enrolments.IgnoreQueryFilters()
            .Where(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active).Select(e => e.StudentId).ToListAsync();
        return active.Count == capacity && !active.Any(originallyEnrolled.Contains);
    }
}
