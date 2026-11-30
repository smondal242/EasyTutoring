using System.Text;
using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

[Collection("db")]
public class TeachingTests(DbFixture fx)
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF");

    private record World(Guid TeacherUser, Guid TeacherId, Guid OtherTeacherUser, Guid SeriesId, Guid OtherSeriesId,
        Guid PastSessionId, Guid ParentUser, Guid StrangerParentUser, Guid Kid1, Guid Kid2);

    /// <summary>
    /// Two fresh teachers with logins; teacher A's class has 2 enrolled kids (one parent) and a lesson 2 days ago.
    /// Teacher B has their own class. A second parent has a child in neither class.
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
        var tu = User("Tara Teacher", Role.Teacher);
        var ou = User("Omar Other", Role.Teacher);
        var parent = User("Pia Parent", Role.Parent);
        var stranger = User("Stan Stranger", Role.Parent);
        var teacher = new Teacher { TenantId = t, Name = "Tara Teacher", UserId = tu.Id };
        var other = new Teacher { TenantId = t, Name = "Omar Other", UserId = ou.Id };
        db.Teachers.AddRange(teacher, other);

        ClassSeries Class(string title, Teacher by) => new()
        {
            TenantId = t, Title = title, Subject = "Maths", TeacherId = by.Id, Capacity = 8, DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(16, 0), StartDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-30),
            EndDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30)
        };
        var mine = Class($"Tara class {Guid.NewGuid():N}"[..18], teacher);
        var theirs = Class($"Omar class {Guid.NewGuid():N}"[..18], other);
        db.ClassSeries.AddRange(mine, theirs);
        var past = new ClassSession { TenantId = t, SeriesId = mine.Id, StartsAt = now.AddDays(-2), EndsAt = now.AddDays(-2).AddHours(1) };
        db.ClassSessions.AddRange(past,
            new ClassSession { TenantId = t, SeriesId = mine.Id, StartsAt = now.AddDays(5), EndsAt = now.AddDays(5).AddHours(1) });

        Student Kid(string name, AppUser guardian, ClassSeries? enrolIn)
        {
            var s = new Student { TenantId = t, FirstName = name };
            db.Students.Add(s);
            db.StudentGuardians.Add(new StudentGuardian { TenantId = t, StudentId = s.Id, UserId = guardian.Id });
            if (enrolIn is not null) db.Enrolments.Add(new Enrolment { TenantId = t, StudentId = s.Id, SeriesId = enrolIn.Id });
            return s;
        }
        var k1 = Kid("Kai", parent, mine);
        var k2 = Kid("Lia", parent, mine);
        Kid("Sol", stranger, theirs);
        await db.SaveChangesAsync();
        return new(tu.Id, teacher.Id, ou.Id, mine.Id, theirs.Id, past.Id, parent.Id, stranger.Id, k1.Id, k2.Id);
    }

    private AsyncServiceScope As(Guid user, Role role) => fx.Scope(fx.TenantA, user, role);
    private static TeachingService Teaching(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<TeachingService>();
    private static CurriculumService Curricula(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<CurriculumService>();

    [SkippableFact]
    public async Task Teachers_only_see_and_manage_their_own_classes()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using var scope = As(w.TeacherUser, Role.Teacher);
        var svc = Teaching(scope);

        var overview = await svc.OverviewAsync(default);
        Assert.Equal(Outcome.Ok, overview.Outcome);
        Assert.Contains(overview.Value!.Classes, c => c.Id == w.SeriesId);
        Assert.DoesNotContain(overview.Value.Classes, c => c.Id == w.OtherSeriesId);
        Assert.Contains(overview.Value.NeedsWrapUp, s => s.SessionId == w.PastSessionId);

        Assert.Equal(Outcome.NotFound, (await svc.ClassAsync(w.OtherSeriesId, default)).Outcome);
        Assert.Equal(Outcome.NotFound, (await svc.CreateHomeworkAsync(w.OtherSeriesId, new("Sneaky", null, null), null, default)).Outcome);

        var detail = await svc.ClassAsync(w.SeriesId, default);
        Assert.Equal(["Kai", "Lia"], detail.Value!.Roster.Select(r => r.FirstName));
        Assert.All(detail.Value.Roster, r => Assert.Equal("Pia", r.ParentFirstNames));   // first name only, no email
    }

    [SkippableFact]
    public async Task Homework_with_a_pdf_reaches_parents_of_enrolled_children_only()
    {
        fx.RequireDocker();
        var w = await Arrange();
        Guid homeworkId, fileId;
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            var svc = Teaching(scope);
            var hw = await svc.CreateHomeworkAsync(w.SeriesId, new("Fractions worksheet", "Questions 1-10", new DateOnly(2027, 3, 1)), null, default);
            Assert.Equal(Outcome.Ok, hw.Outcome);
            homeworkId = hw.Value;
            Assert.Equal(Outcome.Invalid, (await svc.AddAttachmentAsync(homeworkId, "virus.pdf", Encoding.ASCII.GetBytes("MZ not a pdf"), default)).Outcome);
            var file = await svc.AddAttachmentAsync(homeworkId, "../../etc/worksheet.pdf", Pdf, default);
            Assert.Equal(Outcome.Ok, file.Outcome);
            Assert.Equal("worksheet.pdf", file.Value!.FileName);   // path parts stripped
            fileId = file.Value.Id;
        }

        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            var svc = Teaching(scope);
            var learning = await svc.LearningAsync(default);
            var kai = learning.Single(l => l.StudentId == w.Kid1 && l.SeriesId == w.SeriesId);
            var hw = Assert.Single(kai.Homework);
            Assert.Equal("Fractions worksheet", hw.Title);
            Assert.Equal(fileId, Assert.Single(hw.Attachments).Id);
            var download = await svc.DownloadAsync(fileId, default);
            Assert.NotNull(download);
            Assert.Equal(Pdf, download.Value.Content);
            // Parents cannot post homework.
            Assert.Equal(Outcome.NotFound, (await svc.CreateHomeworkAsync(w.SeriesId, new("Nope", null, null), null, default)).Outcome);
        }

        await using (var scope = As(w.StrangerParentUser, Role.Parent))
        {
            var svc = Teaching(scope);
            Assert.Null(await svc.DownloadAsync(fileId, default));
            Assert.DoesNotContain(await svc.LearningAsync(default), l => l.SeriesId == w.SeriesId);
        }

        await using (var scope = As(w.OtherTeacherUser, Role.Teacher))
            Assert.Null(await Teaching(scope).DownloadAsync(fileId, default));

        await using var owner = fx.OwnerDb();
        Assert.Equal(1, await owner.Notifications.IgnoreQueryFilters().CountAsync(n => n.UserId == w.ParentUser && n.Type == "homework_set"));
        Assert.False(await owner.Notifications.IgnoreQueryFilters().AnyAsync(n => n.UserId == w.StrangerParentUser && n.Type == "homework_set"));
    }

    [SkippableFact]
    public async Task Wrap_up_records_attendance_topic_progress_a_shared_note_and_homework()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            var cur = await Curricula(scope).CreateAsync(new("Term plan", "Maths", null,
                [new(null, "Place value", null, 1), new(null, "Fractions", null, 2), new(null, "Decimals", null, 3)], null), default);
            Assert.Equal(Outcome.Ok, cur.Outcome);
            Assert.Equal(Outcome.Ok, (await Curricula(scope).AssignAsync(w.SeriesId, cur.Value, default)).Outcome);

            var svc = Teaching(scope);
            var form = (await svc.GetWrapUpAsync(w.PastSessionId, default)).Value!;
            Assert.Equal(3, form.Topics.Count);
            var (place, fractions) = (form.Topics[0].Id, form.Topics[1].Id);

            var saved = await svc.SaveWrapUpAsync(w.PastSessionId, new(
                [new(w.Kid1, AttendanceStatus.Present), new(w.Kid2, AttendanceStatus.Absent)],
                [place], [fractions], "Great energy today. Practise times tables.", true,
                new("Times tables sheet", null, null)), default);
            Assert.Equal(Outcome.Ok, saved.Outcome);
            Assert.NotNull(saved.Value);   // homework id

            var detail = (await svc.ClassAsync(w.SeriesId, default)).Value!;
            Assert.Equal((1, 1, 3), (detail.Curriculum!.Covered, detail.Curriculum.Partial, detail.Curriculum.Total));
            Assert.Equal(1, detail.Roster.Single(r => r.StudentId == w.Kid1).Present);
            Assert.Equal(1, detail.Roster.Single(r => r.StudentId == w.Kid2).Absent);
            Assert.True(detail.Sessions.Single(s => s.SessionId == w.PastSessionId).WrappedUp);
            Assert.Contains(detail.Homework, h => h.Title == "Times tables sheet" && h.SessionId == w.PastSessionId);

            // Editing the wrap-up and unticking a topic reverts what this lesson recorded.
            Assert.Equal(Outcome.Ok, (await svc.SaveWrapUpAsync(w.PastSessionId, new(null, [], [fractions], null, false, null), default)).Outcome);
            var again = (await svc.ClassAsync(w.SeriesId, default)).Value!.Curriculum!;
            Assert.Equal((0, 1), (again.Covered, again.Partial));
        }

        await using (var scope = As(w.ParentUser, Role.Parent))
        {
            var kai = (await Teaching(scope).LearningAsync(default)).Single(l => l.StudentId == w.Kid1);
            Assert.Equal(1, kai.Present);
            Assert.Equal(3, kai.Curriculum!.Total);
            Assert.Empty(kai.Notes);   // the edit above stopped sharing the note
        }
    }

    [SkippableFact]
    public async Task Shared_lesson_notes_are_visible_to_parents_private_ones_are_not()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using (var scope = As(w.TeacherUser, Role.Teacher))
            await Teaching(scope).SaveWrapUpAsync(w.PastSessionId, new(null, null, null, "Kai was a bit distracted.", false, null), default);
        await using (var scope = As(w.ParentUser, Role.Parent))
            Assert.Empty((await Teaching(scope).LearningAsync(default)).Single(l => l.StudentId == w.Kid1).Notes);

        await using (var scope = As(w.TeacherUser, Role.Teacher))
            await Teaching(scope).SaveWrapUpAsync(w.PastSessionId, new(null, null, null, "We finished chapter 2.", true, null), default);
        await using (var scope = As(w.ParentUser, Role.Parent))
            Assert.Equal("We finished chapter 2.", Assert.Single((await Teaching(scope).LearningAsync(default)).Single(l => l.StudentId == w.Kid1).Notes).Note);
    }

    [SkippableFact]
    public async Task Teachers_cannot_edit_or_use_another_teachers_curriculum_but_the_owner_can()
    {
        fx.RequireDocker();
        var w = await Arrange();
        Guid theirs;
        await using (var scope = As(w.OtherTeacherUser, Role.Teacher))
            theirs = (await Curricula(scope).CreateAsync(new("Omar's plan", "Maths", null, [new(null, "Topic", null, null)], null), default)).Value;

        await using (var scope = As(w.TeacherUser, Role.Teacher))
        {
            var c = Curricula(scope);
            Assert.Equal(Outcome.NotFound, (await c.GetAsync(theirs, default)).Outcome);
            Assert.Equal(Outcome.NotFound, (await c.UpdateAsync(theirs, new("Hijacked", "Maths", null, null, null), default)).Outcome);
            Assert.Equal(Outcome.Invalid, (await c.AssignAsync(w.SeriesId, theirs, default)).Outcome);
            Assert.DoesNotContain((await c.ListAsync(default)).Value!, x => x.Id == theirs);
        }

        Guid ownerUser;
        await using (var db = fx.OwnerDb())
            ownerUser = await db.Memberships.Where(m => m.TenantId == fx.TenantA && m.Role == Role.Owner).Select(m => m.UserId).FirstAsync();
        await using (var scope = As(ownerUser, Role.Owner))
        {
            Assert.Equal(Outcome.Ok, (await Curricula(scope).UpdateAsync(theirs, new("Renamed by owner", "Maths", null, null, null), default)).Outcome);
            Assert.Equal(Outcome.Ok, (await Curricula(scope).AssignAsync(w.SeriesId, theirs, default)).Outcome);
            Assert.Equal(Outcome.Ok, (await Teaching(scope).CreateHomeworkAsync(w.SeriesId, new("Owner homework", null, null), null, default)).Outcome);
            // Cannot delete a curriculum a class is using.
            Assert.Equal(Outcome.Conflict, (await Curricula(scope).DeleteAsync(theirs, default)).Outcome);
        }
    }

    [SkippableFact]
    public async Task Parents_cannot_reach_teacher_screens_or_wrap_up_lessons()
    {
        fx.RequireDocker();
        var w = await Arrange();
        await using var scope = As(w.ParentUser, Role.Parent);
        var svc = Teaching(scope);
        Assert.Equal(Outcome.Forbidden, (await svc.OverviewAsync(default)).Outcome);
        Assert.Equal(Outcome.NotFound, (await svc.ClassAsync(w.SeriesId, default)).Outcome);
        Assert.Equal(Outcome.NotFound, (await svc.GetWrapUpAsync(w.PastSessionId, default)).Outcome);
        Assert.Equal(Outcome.NotFound, (await svc.SaveWrapUpAsync(w.PastSessionId, new(null, null, null, "x", true, null), default)).Outcome);
        Assert.Equal(Outcome.Forbidden, (await Curricula(scope).ListAsync(default)).Outcome);
    }

    [Fact]
    public void Only_real_pdfs_are_accepted_and_file_names_are_cleaned()
    {
        Assert.True(TeachingService.IsPdf(Pdf));
        Assert.False(TeachingService.IsPdf(Encoding.ASCII.GetBytes("<html><script>")));
        Assert.Equal("report.pdf", TeachingService.SafeFileName("C:\\fakepath\\report.pdf"));
        Assert.Equal("notes.txt.pdf", TeachingService.SafeFileName("notes.txt"));
        Assert.Equal("document.pdf", TeachingService.SafeFileName("\"<>|"));
    }
}
