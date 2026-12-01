using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

[Collection("db")]
public class ClassManagementTests(DbFixture fx)
{
    private record Arranged(Guid SeriesId, Guid TeacherId, Guid OtherTeacherId, Guid GuardianId, List<Guid> StudentIds);

    /// <summary>A class (Mondays 3pm, with generated sessions) in tenant A and N students sharing one guardian.</summary>
    private async Task<Arranged> Arrange(int capacity, int students)
    {
        fx.Clock.Now = DateTimeOffset.UtcNow;
        await using var owner = fx.OwnerDb();
        var teachers = await owner.Teachers.IgnoreQueryFilters().Where(t => t.TenantId == fx.TenantA).Take(2).ToListAsync();
        var guardian = await (from m in owner.Memberships where m.TenantId == fx.TenantA && m.Role == Role.Parent select m.UserId).FirstAsync();

        var series = new ClassSeries
        {
            TenantId = fx.TenantA, Title = $"Edit test {Guid.NewGuid():N}"[..20], SubjectId = await fx.SubjectIdAsync(fx.TenantA), YearLevel = 5, TeacherId = teachers[0].Id,
            Capacity = capacity, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(15, 0),
            StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 3, 29)
        };
        owner.ClassSeries.Add(series);
        foreach (var (s, e) in SessionGenerator.Generate(series.DayOfWeek, series.StartTime, 60, series.StartDate, series.EndDate, "Australia/Sydney"))
            owner.ClassSessions.Add(new ClassSession { TenantId = fx.TenantA, SeriesId = series.Id, StartsAt = s, EndsAt = e });
        var ids = new List<Guid>();
        for (var i = 0; i < students; i++)
        {
            var st = new Student { TenantId = fx.TenantA, FirstName = $"Kid{i}" };
            owner.Students.Add(st);
            owner.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = st.Id, UserId = guardian });
            ids.Add(st.Id);
        }
        await owner.SaveChangesAsync();
        return new(series.Id, teachers[0].Id, teachers[^1].Id, guardian, ids);
    }

    private static ClassInput Input(ClassSeries s) => new(s.Title, s.SubjectId, s.YearLevel ?? 5, s.Description, s.TeacherId, s.Capacity, s.PriceCents,
        s.PriceNote, s.DayOfWeek, s.StartTime, s.DurationMinutes, s.StartDate, s.EndDate, s.RoomId);

    private async Task<ClassSeries> Series(Guid id)
    {
        await using var owner = fx.OwnerDb();
        return await owner.ClassSeries.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == id);
    }

    private async Task<Result> AsOwner(Func<ClassService, Task<Result>> action)
    {
        await using var scope = fx.Scope(fx.TenantA, role: Role.Owner);
        return await action(scope.ServiceProvider.GetRequiredService<ClassService>());
    }

    private async Task<Result> Enrol(Guid seriesId, Guid studentId)
    {
        await using var scope = fx.Scope(fx.TenantA);
        return await scope.ServiceProvider.GetRequiredService<EnrolmentService>().EnrolAsync(seriesId, studentId, default);
    }

    private async Task<List<Notification>> NotificationsSince(Guid userId, DateTimeOffset since, string type)
    {
        await using var owner = fx.OwnerDb();
        return await owner.Notifications.IgnoreQueryFilters()
            .Where(n => n.UserId == userId && n.Type == type && n.CreatedAt >= since).ToListAsync();
    }

    [SkippableFact]
    public async Task Changing_the_schedule_rebuilds_upcoming_sessions_and_tells_enrolled_families()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 5, students: 1);
        Assert.Equal(Outcome.Ok, (await Enrol(a.SeriesId, a.StudentIds[0])).Outcome);
        var before = fx.Clock.Now;

        var s = await Series(a.SeriesId);
        var r = await AsOwner(svc => svc.UpdateAsync(a.SeriesId,
            Input(s) with { DayOfWeek = DayOfWeek.Wednesday, StartTime = new TimeOnly(17, 30) }, "Room 2 is being painted.", default));
        Assert.Equal(Outcome.Ok, r.Outcome);

        await using var owner = fx.OwnerDb();
        var sessions = await owner.ClassSessions.IgnoreQueryFilters().Where(x => x.SeriesId == a.SeriesId).ToListAsync();
        Assert.Equal(8, sessions.Count);   // Wednesdays 3 Feb .. 24 Mar 2027
        var sydney = TimeZoneInfo.FindSystemTimeZoneById("Australia/Sydney");
        Assert.All(sessions, x =>
        {
            var local = TimeZoneInfo.ConvertTime(x.StartsAt, sydney);
            Assert.Equal(DayOfWeek.Wednesday, local.DayOfWeek);
            Assert.Equal(new TimeSpan(17, 30, 0), local.TimeOfDay);
        });

        var note = Assert.Single(await NotificationsSince(a.GuardianId, before, "class_updated"));
        Assert.Contains("Wednesdays 5:30 pm", note.Body);
        Assert.Contains("Room 2 is being painted.", note.Body);
    }

    [SkippableFact]
    public async Task Changing_the_teacher_notifies_families()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 5, students: 1);
        Skip.If(a.TeacherId == a.OtherTeacherId, "Seed data has only one teacher");
        await Enrol(a.SeriesId, a.StudentIds[0]);
        var before = fx.Clock.Now;

        var s = await Series(a.SeriesId);
        Assert.Equal(Outcome.Ok, (await AsOwner(svc => svc.UpdateAsync(a.SeriesId, Input(s) with { TeacherId = a.OtherTeacherId }, null, default))).Outcome);

        Assert.Equal(a.OtherTeacherId, (await Series(a.SeriesId)).TeacherId);
        var note = Assert.Single(await NotificationsSince(a.GuardianId, before, "class_updated"));
        Assert.Contains("New teacher", note.Body);
    }

    [SkippableFact]
    public async Task Capacity_cannot_drop_below_enrolled_students()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 3, students: 3);
        foreach (var id in a.StudentIds) await Enrol(a.SeriesId, id);

        var s = await Series(a.SeriesId);
        var r = await AsOwner(svc => svc.UpdateAsync(a.SeriesId, Input(s) with { Capacity = 2 }, null, default));
        Assert.Equal(Outcome.Conflict, r.Outcome);
        Assert.Equal(3, (await Series(a.SeriesId)).Capacity);
    }

    [SkippableFact]
    public async Task Extra_capacity_is_offered_to_the_waitlist_first()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 1, students: 2);
        await Enrol(a.SeriesId, a.StudentIds[0]);
        await using (var scope = fx.Scope(fx.TenantA))
            Assert.Equal(Outcome.Ok, (await scope.ServiceProvider.GetRequiredService<EnrolmentService>()
                .JoinWaitlistAsync(a.SeriesId, a.StudentIds[1], default)).Outcome);

        var s = await Series(a.SeriesId);
        Assert.Equal(Outcome.Ok, (await AsOwner(svc => svc.UpdateAsync(a.SeriesId, Input(s) with { Capacity = 2 }, null, default))).Outcome);

        await using var owner = fx.OwnerDb();
        var w = await owner.WaitlistEntries.IgnoreQueryFilters().SingleAsync(x => x.SeriesId == a.SeriesId);
        Assert.Equal(WaitlistStatus.Offered, w.Status);
    }

    [SkippableFact]
    public async Task Deleting_a_class_releases_places_cancels_sessions_and_notifies_families()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 1, students: 2);
        await Enrol(a.SeriesId, a.StudentIds[0]);
        await using (var scope = fx.Scope(fx.TenantA))
            await scope.ServiceProvider.GetRequiredService<EnrolmentService>().JoinWaitlistAsync(a.SeriesId, a.StudentIds[1], default);
        var before = fx.Clock.Now;

        Assert.Equal(Outcome.Ok, (await AsOwner(svc => svc.DeleteAsync(a.SeriesId, "Not enough teachers this term.", default))).Outcome);

        await using var owner = fx.OwnerDb();
        Assert.Equal(ClassStatus.Archived, (await Series(a.SeriesId)).Status);
        Assert.False(await owner.Enrolments.IgnoreQueryFilters().AnyAsync(e => e.SeriesId == a.SeriesId && e.Status == EnrolmentStatus.Active));
        Assert.False(await owner.WaitlistEntries.IgnoreQueryFilters().AnyAsync(w => w.SeriesId == a.SeriesId
            && (w.Status == WaitlistStatus.Waiting || w.Status == WaitlistStatus.Offered)));
        Assert.False(await owner.ClassSessions.IgnoreQueryFilters().AnyAsync(x => x.SeriesId == a.SeriesId && x.Status == SessionStatus.Scheduled));

        var note = Assert.Single(await NotificationsSince(a.GuardianId, before, "class_deleted"));   // one per guardian, not per child
        Assert.Contains("Not enough teachers this term.", note.Body);

        // A deleted class can no longer be edited or booked.
        Assert.Equal(Outcome.NotFound, (await AsOwner(svc => svc.DeleteAsync(a.SeriesId, null, default))).Outcome);
        Assert.Equal(Outcome.NotFound, (await Enrol(a.SeriesId, a.StudentIds[1])).Outcome);
    }

    [SkippableFact]
    public async Task Parents_cannot_edit_or_delete_classes()
    {
        fx.RequireDocker();
        var a = await Arrange(capacity: 2, students: 1);
        var s = await Series(a.SeriesId);
        await using var scope = fx.Scope(fx.TenantA, a.GuardianId, Role.Parent);
        var svc = scope.ServiceProvider.GetRequiredService<ClassService>();

        Assert.Equal(Outcome.Forbidden, (await svc.UpdateAsync(a.SeriesId, Input(s) with { Capacity = 9 }, null, default)).Outcome);
        Assert.Equal(Outcome.Forbidden, (await svc.DeleteAsync(a.SeriesId, null, default)).Outcome);
        Assert.Equal(2, (await Series(a.SeriesId)).Capacity);
    }
}
