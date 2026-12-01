using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

[Collection("db")]
public class EnrolmentTests(DbFixture fx)
{
    private record Arranged(Guid SeriesId, List<Guid> StudentIds);

    /// <summary>Creates a fresh class with the given capacity and N students (with a guardian) in tenant A.</summary>
    private async Task<Arranged> Arrange(int capacity, int students)
    {
        fx.Clock.Now = DateTimeOffset.UtcNow;   // tests share the fixture; start each from "now"
        await using var owner = fx.OwnerDb();
        var teacher = await owner.Teachers.IgnoreQueryFilters().FirstAsync(t => t.TenantId == fx.TenantA);
        var guardian = await (from m in owner.Memberships where m.TenantId == fx.TenantA && m.Role == Core.Tenancy.Role.Parent select m.UserId).FirstAsync();

        var series = new ClassSeries
        {
            TenantId = fx.TenantA, Title = $"Test class {Guid.NewGuid():N}"[..20], SubjectId = await fx.SubjectIdAsync(fx.TenantA), YearLevel = 5, TeacherId = teacher.Id,
            Capacity = capacity, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(15, 0),
            StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 1)
        };
        owner.ClassSeries.Add(series);
        var ids = new List<Guid>();
        for (var i = 0; i < students; i++)
        {
            var s = new Student { TenantId = fx.TenantA, FirstName = $"Kid{i}" };
            owner.Students.Add(s);
            owner.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = s.Id, UserId = guardian });
            ids.Add(s.Id);
        }
        await owner.SaveChangesAsync();
        return new(series.Id, ids);
    }

    private async Task<Result> Do(Func<EnrolmentService, Task<Result>> action)
    {
        await using var scope = fx.Scope(fx.TenantA);
        return await action(scope.ServiceProvider.GetRequiredService<EnrolmentService>());
    }

    private async Task<(int active, int offered, int waiting)> Counts(Guid seriesId)
    {
        await using var owner = fx.OwnerDb();
        return (
            await owner.Enrolments.IgnoreQueryFilters().CountAsync(e => e.SeriesId == seriesId && e.Status == EnrolmentStatus.Active),
            await owner.WaitlistEntries.IgnoreQueryFilters().CountAsync(w => w.SeriesId == seriesId && w.Status == WaitlistStatus.Offered),
            await owner.WaitlistEntries.IgnoreQueryFilters().CountAsync(w => w.SeriesId == seriesId && w.Status == WaitlistStatus.Waiting));
    }

    [SkippableFact]
    public async Task Concurrent_enrolments_never_exceed_capacity()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 3, students: 20);

        var results = await Task.WhenAll(a.StudentIds.Select(id =>
            Task.Run(() => Do(s => s.EnrolAsync(a.SeriesId, id, CancellationToken.None)))));

        Assert.Equal(3, results.Count(r => r.Outcome == Outcome.Ok));
        Assert.Equal(17, results.Count(r => r.Outcome == Outcome.Full));
        Assert.Equal(3, (await Counts(a.SeriesId)).active);
    }

    [SkippableFact]
    public async Task Double_enrolling_the_same_student_is_a_conflict()
    {
        fx.RequireDocker();
        var a = await Arrange(5, 1);
        Assert.Equal(Outcome.Ok, (await Do(s => s.EnrolAsync(a.SeriesId, a.StudentIds[0], default))).Outcome);
        Assert.Equal(Outcome.Conflict, (await Do(s => s.EnrolAsync(a.SeriesId, a.StudentIds[0], default))).Outcome);
    }

    [SkippableFact]
    public async Task Cancelling_offers_the_seat_to_the_first_waiting_family_and_holds_it()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 1, students: 4);      // 0 enrolled, 1 waiting-to-be, etc.
        var (first, second, third, walkIn) = (a.StudentIds[0], a.StudentIds[1], a.StudentIds[2], a.StudentIds[3]);

        var enrol = await Do(s => s.EnrolAsync(a.SeriesId, first, default));
        Assert.Equal(Outcome.Ok, enrol.Outcome);

        fx.Clock.Now = DateTimeOffset.UtcNow;
        Assert.Equal(Outcome.Ok, (await Do(s => s.JoinWaitlistAsync(a.SeriesId, second, default))).Outcome);
        fx.Clock.Now = fx.Clock.Now.AddMinutes(1);
        Assert.Equal(Outcome.Ok, (await Do(s => s.JoinWaitlistAsync(a.SeriesId, third, default))).Outcome);

        // Cancel -> FIFO offer to `second`
        Assert.Equal(Outcome.Ok, (await Do(s => s.CancelEnrolmentAsync(enrol.Id!.Value, default))).Outcome);
        var c = await Counts(a.SeriesId);
        Assert.Equal((0, 1, 1), c);

        // The held seat is not available to a walk-in.
        Assert.Equal(Outcome.Full, (await Do(s => s.EnrolAsync(a.SeriesId, walkIn, default))).Outcome);

        await using var owner = fx.OwnerDb();
        var offer = await owner.WaitlistEntries.IgnoreQueryFilters()
            .SingleAsync(w => w.SeriesId == a.SeriesId && w.StudentId == second);
        Assert.Equal(WaitlistStatus.Offered, offer.Status);

        // Accepting converts the offer to an enrolment.
        Assert.Equal(Outcome.Ok, (await Do(s => s.AcceptOfferAsync(offer.Id, default))).Outcome);
        Assert.Equal((1, 0, 1), await Counts(a.SeriesId));
    }

    [SkippableFact]
    public async Task Expired_offers_pass_to_the_next_family()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 1, students: 3);
        var (first, second, third) = (a.StudentIds[0], a.StudentIds[1], a.StudentIds[2]);

        fx.Clock.Now = DateTimeOffset.UtcNow;
        var enrol = await Do(s => s.EnrolAsync(a.SeriesId, first, default));
        await Do(s => s.JoinWaitlistAsync(a.SeriesId, second, default));
        fx.Clock.Now = fx.Clock.Now.AddMinutes(1);
        await Do(s => s.JoinWaitlistAsync(a.SeriesId, third, default));
        await Do(s => s.CancelEnrolmentAsync(enrol.Id!.Value, default));   // offer -> second

        fx.Clock.Now = fx.Clock.Now.AddHours(25);                           // offer lapses
        await using (var scope = fx.Scope(fx.TenantA))
        {
            var expired = await scope.ServiceProvider.GetRequiredService<EnrolmentService>().ExpireOffersAsync(default);
            Assert.Equal(1, expired);
        }

        await using var owner = fx.OwnerDb();
        var entries = await owner.WaitlistEntries.IgnoreQueryFilters().Where(w => w.SeriesId == a.SeriesId).ToListAsync();
        Assert.Equal(WaitlistStatus.Expired, entries.Single(w => w.StudentId == second).Status);
        Assert.Equal(WaitlistStatus.Offered, entries.Single(w => w.StudentId == third).Status);
    }

    [SkippableFact]
    public async Task Cannot_join_the_waitlist_while_seats_are_available()
    {
        fx.RequireDocker();
        var a = await Arrange(5, 1);
        Assert.Equal(Outcome.SeatsAvailable, (await Do(s => s.JoinWaitlistAsync(a.SeriesId, a.StudentIds[0], default))).Outcome);
    }
}
