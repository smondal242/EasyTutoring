using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

/// <summary>The centre's subject list (owner-only) and classes choosing a subject and a single year level.</summary>
[Collection("db")]
public class SubjectTests(DbFixture fx)
{
    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..Math.Min(40, prefix.Length + 9)];

    private AsyncServiceScope Owner() => fx.Scope(fx.TenantA, role: Role.Owner);
    private static SubjectService Subjects(AsyncServiceScope s) => s.ServiceProvider.GetRequiredService<SubjectService>();

    private async Task<ClassSeries> MakeClass(Guid subjectId, int? year = 6)
    {
        await using var db = fx.OwnerDb();
        var teacher = await db.Teachers.IgnoreQueryFilters().Where(t => t.TenantId == fx.TenantA).FirstAsync();
        var s = new ClassSeries
        {
            TenantId = fx.TenantA, Title = Unique("Subject class"), SubjectId = subjectId, YearLevel = year, TeacherId = teacher.Id, Capacity = 6,
            DayOfWeek = DayOfWeek.Wednesday, StartTime = new TimeOnly(17, 0), DurationMinutes = 60,
            StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 30)
        };
        db.ClassSeries.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    private static ClassInput Input(ClassSeries s) => new(s.Title, s.SubjectId, s.YearLevel ?? 6, s.Description, s.TeacherId, s.Capacity, s.PriceCents,
        s.PriceNote, s.DayOfWeek, s.StartTime, s.DurationMinutes, s.StartDate, s.EndDate, s.RoomId);

    [SkippableFact]
    public async Task Only_the_owner_can_see_or_change_subjects()
    {
        fx.RequireDocker();
        Guid id;
        await using (var scope = Owner())
            id = (await Subjects(scope).CreateAsync(new(Unique("Locked"), false), default)).Value;

        foreach (var role in new[] { Role.Teacher, Role.Parent })
        {
            await using var scope = fx.Scope(fx.TenantA, role: role);
            var svc = Subjects(scope);
            Assert.Equal(Outcome.Forbidden, (await svc.ListAsync(default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.CreateAsync(new("Nope", false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.UpdateAsync(id, new("Nope", false), default)).Outcome);
            Assert.Equal(Outcome.Forbidden, (await svc.DeleteAsync(id, default)).Outcome);
        }
    }

    [SkippableFact]
    public async Task A_subject_name_is_unique_ignoring_case_and_must_be_sensible()
    {
        fx.RequireDocker();
        await using var scope = Owner();
        var svc = Subjects(scope);
        var name = Unique("Latin");
        var made = await svc.CreateAsync(new("  " + name + "  ", false), default);
        Assert.Equal(Outcome.Ok, made.Outcome);

        Assert.Equal(Outcome.Conflict, (await svc.CreateAsync(new(name.ToUpperInvariant(), false), default)).Outcome);   // "LATIN" is still "Latin"
        Assert.Equal(Outcome.Invalid, (await svc.CreateAsync(new("   ", false), default)).Outcome);
        Assert.Equal(Outcome.Invalid, (await svc.CreateAsync(new(new string('x', SubjectRules.MaxNameLength + 1), false), default)).Outcome);

        var other = await svc.CreateAsync(new(Unique("Greek"), false), default);
        Assert.Equal(Outcome.Conflict, (await svc.UpdateAsync(other.Value, new(name.ToLowerInvariant(), false), default)).Outcome);   // rename onto an existing one
        Assert.Equal(Outcome.Ok, (await svc.UpdateAsync(made.Value, new(name, true), default)).Outcome);                              // keeping its own name is fine
    }

    [SkippableFact]
    public async Task A_new_centre_gets_the_default_subjects_the_first_time_the_owner_opens_the_list()
    {
        fx.RequireDocker();
        Guid tenantId;
        await using (var db = fx.OwnerDb())
        {
            var t = new Tenant { Name = "Fresh centre", Slug = "fresh-" + Guid.NewGuid().ToString("N")[..8] };
            db.Tenants.Add(t);
            await db.SaveChangesAsync();
            tenantId = t.Id;
        }
        await using var scope = fx.Scope(tenantId, role: Role.Owner);
        var list = await Subjects(scope).ListAsync(default);
        Assert.Equal(Outcome.Ok, list.Outcome);
        Assert.Equal(SubjectRules.Defaults.OrderBy(x => x), list.Value!.Select(s => s.Name).OrderBy(x => x));
        Assert.Equal(SubjectRules.Defaults.Count, (await Subjects(scope).ListAsync(default)).Value!.Count);   // opening it again adds nothing
    }

    [SkippableFact]
    public async Task A_subject_a_class_used_is_archived_not_deleted_and_an_unused_one_can_go()
    {
        fx.RequireDocker();
        await using var scope = Owner();
        var svc = Subjects(scope);
        var used = (await svc.CreateAsync(new(Unique("Used"), false), default)).Value;
        var unused = (await svc.CreateAsync(new(Unique("Unused"), false), default)).Value;
        await MakeClass(used);

        Assert.Equal(Outcome.Conflict, (await svc.DeleteAsync(used, default)).Outcome);
        Assert.Equal(Outcome.Ok, (await svc.DeleteAsync(unused, default)).Outcome);
        Assert.Equal(Outcome.NotFound, (await svc.DeleteAsync(unused, default)).Outcome);
        var list = (await svc.ListAsync(default)).Value!;
        Assert.Contains(list, s => s.Id == used && s.UsedBy.Count == 1);
        Assert.DoesNotContain(list, s => s.Id == unused);
    }

    [SkippableFact]
    public async Task A_class_can_only_pick_a_live_subject_from_its_own_centre_but_may_keep_an_archived_one()
    {
        fx.RequireDocker();
        var theirs = await fx.SubjectIdAsync(fx.TenantB, "Only at Bright Minds");
        await using var scope = Owner();
        var svc = Subjects(scope);
        var classes = scope.ServiceProvider.GetRequiredService<ClassService>();
        var archived = (await svc.CreateAsync(new(Unique("Retired"), false), default)).Value;
        var live = (await svc.CreateAsync(new(Unique("Live"), false), default)).Value;
        var cls = await MakeClass(archived);
        await svc.UpdateAsync(archived, new((await svc.ListAsync(default)).Value!.First(s => s.Id == archived).Name, true), default);

        // Another centre's subject, an archived one and a made-up id are all refused for a class that does not already have them.
        Assert.Equal(Outcome.Invalid, (await classes.UpdateAsync(cls.Id, Input(cls) with { SubjectId = theirs }, null, default)).Outcome);
        Assert.Equal(Outcome.Invalid, (await classes.UpdateAsync(cls.Id, Input(cls) with { SubjectId = Guid.NewGuid() }, null, default)).Outcome);
        var fresh = await MakeClass(live);
        Assert.Equal(Outcome.Invalid, (await classes.UpdateAsync(fresh.Id, Input(fresh) with { SubjectId = archived }, null, default)).Outcome);

        // The class that already teaches the archived subject keeps it (editing a fee must not fail), and can move to a live one.
        Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(cls.Id, Input(cls) with { PriceCents = 4400 }, null, default)).Outcome);
        Assert.Equal(Outcome.Ok, (await classes.UpdateAsync(cls.Id, Input(cls) with { SubjectId = live }, null, default)).Outcome);
        await using var check = fx.OwnerDb();
        Assert.Equal(live, (await check.ClassSeries.IgnoreQueryFilters().SingleAsync(c => c.Id == cls.Id)).SubjectId);
    }

    [SkippableFact]
    public async Task Changing_a_classes_year_or_subject_tells_families_and_is_saved()
    {
        fx.RequireDocker();
        var maths = await fx.SubjectIdAsync(fx.TenantA, "Maths");
        var english = await fx.SubjectIdAsync(fx.TenantA, "English");
        var cls = await MakeClass(maths, 6);
        Guid parent;
        await using (var db = fx.OwnerDb())
        {
            parent = await db.Memberships.Where(m => m.TenantId == fx.TenantA && m.Role == Role.Parent).Select(m => m.UserId).FirstAsync();
            var kid = new Student { TenantId = fx.TenantA, FirstName = "Yearly" };
            db.Students.Add(kid);
            db.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = kid.Id, UserId = parent });
            db.Enrolments.Add(new Enrolment { TenantId = fx.TenantA, StudentId = kid.Id, SeriesId = cls.Id });
            await db.SaveChangesAsync();
        }
        await using (var scope = Owner())
            Assert.Equal(Outcome.Ok, (await scope.ServiceProvider.GetRequiredService<ClassService>()
                .UpdateAsync(cls.Id, Input(cls) with { YearLevel = 7, SubjectId = english }, null, default)).Outcome);

        await using var check = fx.OwnerDb();
        var saved = await check.ClassSeries.IgnoreQueryFilters().SingleAsync(c => c.Id == cls.Id);
        Assert.Equal(7, saved.YearLevel);
        Assert.Equal(english, saved.SubjectId);
        var alert = await check.Notifications.IgnoreQueryFilters()
            .Where(n => n.UserId == parent && n.Type == "class_updated" && n.Title.Contains(cls.Title)).OrderByDescending(n => n.CreatedAt).FirstAsync();
        Assert.Contains("New year level: Year 7.", alert.Body);
        Assert.Contains("New subject: English.", alert.Body);
    }

    [SkippableFact]
    public async Task One_centre_cannot_see_or_use_another_centres_subjects()
    {
        fx.RequireDocker();
        var name = Unique("Private");
        await using (var b = fx.Scope(fx.TenantB, role: Role.Owner))
            Assert.Equal(Outcome.Ok, (await Subjects(b).CreateAsync(new(name, false), default)).Outcome);

        await using var a = Owner();
        var list = (await Subjects(a).ListAsync(default)).Value!;
        Assert.DoesNotContain(list, s => s.Name == name);
    }
}
