using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

/// <summary>Phase 3: tests and scores, and the printable term report.</summary>
[Collection("db")]
public class ReportTests(DbFixture fx)
{
    private record World(Guid TeacherUser, Guid OtherTeacherUser, Guid SeriesId, Guid OtherSeriesId, Guid PastSessionId,
        Guid ParentUser, Guid StrangerParentUser, Guid Kai, Guid Lia, Guid Sol);

    /// <summary>
    /// Teacher A's class: Kai and Lia (one parent), one lesson 2 days ago. Teacher B's class: Sol (another parent).
    /// </summary>
    private async Task<World> Arrange()
    {
        fx.Clock.Now = DateTimeOffset.UtcNow;
        var now = fx.Clock.Now;
        await using var db = fx.OwnerDb();
        var t = fx.TenantA;

        AppUser User(string name, Role role)
        {
            var u = new AppUser { Email = $"{name.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local", Name = name };
            db.Users.Add(u);
            db.Memberships.Add(new Membership { TenantId = t, UserId = u.Id, Role = role });
            return u;
        }
        var tu = User("Tess Teacher", Role.Teacher);
        var ou = User("Olly Other", Role.Teacher);
        var parent = User("Pat Parent", Role.Parent);
        var stranger = User("Sam Stranger", Role.Parent);
        var teacher = new Teacher { TenantId = t, Name = "Tess Teacher", UserId = tu.Id };
        var other = new Teacher { TenantId = t, Name = "Olly Other", UserId = ou.Id };
        db.Teachers.AddRange(teacher, other);

        var mathsId = await fx.SubjectIdAsync(t, "Maths");
        ClassSeries Class(string title, Teacher by) => new()
        {
            TenantId = t, Title = title, SubjectId = mathsId, YearLevel = 5, TeacherId = by.Id, Capacity = 8, DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(16, 0), StartDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-30),
            EndDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30)
        };
        var mine = Class($"Rpt class {Guid.NewGuid():N}"[..18], teacher);
        var theirs = Class($"Oth class {Guid.NewGuid():N}"[..18], other);
        db.ClassSeries.AddRange(mine, theirs);
        var past = new ClassSession { TenantId = t, SeriesId = mine.Id, StartsAt = now.AddDays(-2), EndsAt = now.AddDays(-2).AddHours(1) };
        db.ClassSessions.Add(past);

        Student Kid(string name, AppUser guardian, ClassSeries enrolIn)
        {
            var s = new Student { TenantId = t, FirstName = name };
            db.Students.Add(s);
            db.StudentGuardians.Add(new StudentGuardian { TenantId = t, StudentId = s.Id, UserId = guardian.Id });
            db.Enrolments.Add(new Enrolment { TenantId = t, StudentId = s.Id, SeriesId = enrolIn.Id });
            return s;
        }
        var kai = Kid("Kai", parent, mine);
        var lia = Kid("Lia", parent, mine);
        var sol = Kid("Sol", stranger, theirs);
        await db.SaveChangesAsync();
        return new(tu.Id, ou.Id, mine.Id, theirs.Id, past.Id, parent.Id, stranger.Id, kai.Id, lia.Id, sol.Id);
    }

    private AsyncServiceScope As(Guid user, Role role) => fx.Scope(fx.TenantA, user, role);
    private static AssessmentService Tests(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<AssessmentService>();
    private static ReportService Reports(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<ReportService>();

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    [SkippableFact]
    public async Task Scores_are_validated_averaged_and_limited_to_the_classs_teacher()
    {
        fx.RequireDocker();
        var w = await Arrange();
        Guid id;
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            var svc = Tests(scope);
            Assert.Equal(Outcome.Invalid, (await svc.CreateAsync(w.SeriesId, new("  ", Today, 20, false), default)).Outcome);
            Assert.Equal(Outcome.Invalid, (await svc.CreateAsync(w.SeriesId, new("Quiz", Today, 0, false), default)).Outcome);
            Assert.Equal(Outcome.Invalid, (await svc.CreateAsync(w.SeriesId, new("Quiz", default, 20, false), default)).Outcome);
            id = (await svc.CreateAsync(w.SeriesId, new("Fractions quiz", Today, 20, false), default)).Value;

            Assert.Equal(Outcome.Invalid, (await svc.SaveScoresAsync(id, [new(w.Kai, 21)], default)).Outcome);     // above the maximum
            Assert.Equal(Outcome.Invalid, (await svc.SaveScoresAsync(id, [new(w.Kai, -1)], default)).Outcome);
            Assert.Equal(Outcome.Invalid, (await svc.SaveScoresAsync(id, [new(w.Sol, 10)], default)).Outcome);    // not in this class
            Assert.Equal(Outcome.Ok, (await svc.SaveScoresAsync(id, [new(w.Kai, 18), new(w.Lia, 10)], default)).Outcome);

            var row = Assert.Single((await svc.ListAsync(w.SeriesId, default)).Value!);
            Assert.Equal(2, row.Scores.Count);
            Assert.Equal(70m, row.AveragePercent);                                                                 // (90% + 50%) / 2

            // A mark can be cleared, and the maximum cannot drop below an existing score.
            Assert.Equal(Outcome.Ok, (await svc.SaveScoresAsync(id, [new(w.Lia, null)], default)).Outcome);
            Assert.Single((await svc.ListAsync(w.SeriesId, default)).Value!.Single().Scores);
            Assert.Equal(Outcome.Invalid, (await svc.UpdateAsync(id, new("Fractions quiz", Today, 15, false), default)).Outcome);
            Assert.Equal(Outcome.Ok, (await svc.UpdateAsync(id, new("Fractions quiz", Today, 20, false), default)).Outcome);
        }

        await using (var scope = As(w.OtherTeacherUser, Role.Teacher))
        {
            Assert.Equal(Outcome.NotFound, (await Tests(scope).ListAsync(w.SeriesId, default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await Tests(scope).CreateAsync(w.SeriesId, new("Mine now", Today, 10, false), default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await Tests(scope).SaveScoresAsync(id, [new(w.Kai, 1)], default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await Tests(scope).UpdateAsync(id, new("x", Today, 10, true), default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await Tests(scope).DeleteAsync(id, default)).Outcome);
        }
        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            Assert.Equal(Outcome.NotFound, (await Tests(scope).ListAsync(w.SeriesId, default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await Tests(scope).SaveScoresAsync(id, [new(w.Kai, 20)], default)).Outcome);
        }

        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            Assert.Equal(Outcome.Ok, (await Tests(scope).DeleteAsync(id, default)).Outcome);
            Assert.Empty((await Tests(scope).ListAsync(w.SeriesId, default)).Value!);
        }
        await using (var db = fx.OwnerDb())
            Assert.False(await db.AssessmentResults.IgnoreQueryFilters().AnyAsync(r => r.AssessmentId == id));   // cascade
    }

    [SkippableFact]
    public async Task Scores_stay_hidden_from_families_until_released_then_each_family_gets_an_alert_without_marks()
    {
        fx.RequireDocker();
        var w = await Arrange();
        Guid id;
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            id = (await Tests(scope).CreateAsync(w.SeriesId, new("Term test", Today, 50, false), default)).Value;
            await Tests(scope).SaveScoresAsync(id, [new(w.Kai, 45)], default);          // Lia has no score
        }
        await using (var scope = As(w.ParentUser, Role.Parent))
            Assert.Empty((await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Value!.Results);
        await using (var db = fx.OwnerDb())
            Assert.False(await db.Notifications.IgnoreQueryFilters().AnyAsync(n => n.UserId == w.ParentUser && n.Type == "result_released"));

        await using (var scope = As(w.TeacherUser, Role.Teacher))
            Assert.Equal(Outcome.Ok, (await Tests(scope).UpdateAsync(id, new("Term test", Today, 50, true), default)).Outcome);

        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            var r = Assert.Single((await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Value!.Results);
            Assert.Equal(("Term test", 45m, 50m, 90m), (r.Title, r.Score, r.MaxScore, r.Percent));
            Assert.Empty((await Reports(scope).TermReportAsync(w.SeriesId, w.Lia, default)).Value!.Results);   // nothing entered for Lia
        }
        await using (var db = fx.OwnerDb())
        {
            var alerts = await db.Notifications.IgnoreQueryFilters().Where(n => n.UserId == w.ParentUser && n.Type == "result_released").ToListAsync();
            var alert = Assert.Single(alerts);                                       // only Kai has a result
            Assert.Contains("Kai", alert.Title);
            Assert.DoesNotContain("45", alert.Body);                                 // marks are never put in the alert
            Assert.False(await db.Notifications.IgnoreQueryFilters().AnyAsync(n => n.UserId == w.StrangerParentUser && n.Type == "result_released"));
        }

        // A score entered after release alerts the family once; a correction does not.
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            await Tests(scope).SaveScoresAsync(id, [new(w.Lia, 30)], default);
            await Tests(scope).SaveScoresAsync(id, [new(w.Lia, 31)], default);
        }
        await using (var db = fx.OwnerDb())
            Assert.Equal(2, await db.Notifications.IgnoreQueryFilters().CountAsync(n => n.UserId == w.ParentUser && n.Type == "result_released"));
    }

    [SkippableFact]
    public async Task Term_report_gathers_attendance_homework_topics_results_and_only_shared_check_ins()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using (var db = fx.OwnerDb())
        {
            db.Attendance.AddRange(
                new Attendance { TenantId = fx.TenantA, SessionId = w.PastSessionId, StudentId = w.Kai, Status = AttendanceStatus.Late },
                new Attendance { TenantId = fx.TenantA, SessionId = w.PastSessionId, StudentId = w.Lia, Status = AttendanceStatus.Absent });
            await db.SaveChangesAsync();
        }
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            var teaching = scope.ServiceProvider.GetRequiredService<TeachingService>();
            var room = scope.ServiceProvider.GetRequiredService<ClassroomService>();
            var hw1 = (await teaching.CreateHomeworkAsync(w.SeriesId, new("Sheet 1", null, null), null, default)).Value;
            var hw2 = (await teaching.CreateHomeworkAsync(w.SeriesId, new("Sheet 2", null, null), null, default)).Value;
            var hw3 = (await teaching.CreateHomeworkAsync(w.SeriesId, new("Sheet 3", null, null), null, default)).Value;
            await room.MarkCompletionAsync(hw1, [new(w.Kai, HomeworkStatus.Done)], default);
            await room.MarkCompletionAsync(hw2, [new(w.Kai, HomeworkStatus.Late)], default);
            await room.MarkCompletionAsync(hw3, [new(w.Kai, HomeworkStatus.Missing)], default);   // 2 of 3 handed in
            await room.AddProgressAsync(w.SeriesId, w.Kai, new(ProgressFlag.NeedsAttention, "Private worry", false), default);
            await room.AddProgressAsync(w.SeriesId, w.Kai, new(ProgressFlag.Excelling, "Great effort", true), default);
            var exam = (await Tests(scope).CreateAsync(w.SeriesId, new("Mid-term", Today, 40, true), default)).Value;
            await Tests(scope).SaveScoresAsync(exam, [new(w.Kai, 30), new(w.Lia, 12)], default);
            var hidden = (await Tests(scope).CreateAsync(w.SeriesId, new("Unreleased quiz", Today, 10, false), default)).Value;
            await Tests(scope).SaveScoresAsync(hidden, [new(w.Kai, 3)], default);
        }

        // The teacher and the parent read the same report.
        foreach (var (user, role) in new[] { (w.TeacherUser, Role.Teacher), (w.ParentUser, Role.Parent) })
        {
            await using var scope = As(user, role);
            var res = await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default);
            Assert.Equal(Outcome.Ok, res.Outcome);
            var r = res.Value!;
            Assert.Equal(("Kai", "Tess Teacher", 1, 1), (r.StudentName, r.TeacherName, r.SessionsHeld, r.SessionsTotal));
            Assert.Equal((0, 1, 0, 100), (r.Attendance.Present, r.Attendance.Late, r.Attendance.Absent, r.Attendance.RatePercent));
            Assert.Equal((1, 1, 1, 67), (r.Homework.Done, r.Homework.Late, r.Homework.Missing, r.Homework.RatePercent));
            var result = Assert.Single(r.Results);                                  // the unreleased quiz is not on it
            Assert.Equal(("Mid-term", 75m), (result.Title, result.Percent));
            var checkIn = Assert.Single(r.CheckIns);                                // the private note is not on it
            Assert.Equal("Great effort", checkIn.Comment);
        }

        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            var lia = (await Reports(scope).TermReportAsync(w.SeriesId, w.Lia, default)).Value!;
            Assert.Equal((0, 0, 1, 0), (lia.Attendance.Present, lia.Attendance.Late, lia.Attendance.Absent, lia.Attendance.RatePercent));
            Assert.Null(lia.Homework.RatePercent);                                  // nothing marked: no rate, not 0%
            Assert.Empty(lia.CheckIns);
        }
    }

    [SkippableFact]
    public async Task Term_report_is_only_for_the_teacher_owner_and_the_students_own_parent()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using (var scope = As(w.OtherTeacherUser, Role.Teacher))
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Outcome);
        await using (var scope = As(w.StrangerParentUser, Role.Parent))
        {
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Outcome);   // someone else's child
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.OtherSeriesId, w.Kai, default)).Outcome);
        }
        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.OtherSeriesId, w.Kai, default)).Outcome);   // not enrolled there
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.SeriesId, w.Sol, default)).Outcome);        // not their child
            Assert.Equal(Outcome.Ok, (await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Outcome);
        }
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            Assert.Equal(Outcome.NotFound, (await Reports(scope).TermReportAsync(w.SeriesId, w.Sol, default)).Outcome);        // student not in the class
            Assert.Equal(Outcome.Ok, (await Reports(scope).TermReportAsync(w.SeriesId, w.Lia, default)).Outcome);
        }
        Guid ownerUser;
        await using (var db = fx.OwnerDb())
            ownerUser = await db.Memberships.Where(m => m.TenantId == fx.TenantA && m.Role == Role.Owner).Select(m => m.UserId).FirstAsync();
        await using (var scope = As(ownerUser, Role.Owner))
            Assert.Equal(Outcome.Ok, (await Reports(scope).TermReportAsync(w.SeriesId, w.Kai, default)).Outcome);
    }
}
