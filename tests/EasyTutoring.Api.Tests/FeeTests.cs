using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Api.Tests;

[Collection("db")]
public class FeeTests(DbFixture fx)
{
    private record Arranged(Guid ParentId, Guid MathsEnrolment, Guid EnglishEnrolment);

    /// <summary>A new parent with two children: Ava in Maths ($420) and Ben in English ($380).</summary>
    private async Task<Arranged> Arrange()
    {
        fx.Clock.Now = DateTimeOffset.UtcNow;
        await using var owner = fx.OwnerDb();
        var teacher = await owner.Teachers.IgnoreQueryFilters().FirstAsync(t => t.TenantId == fx.TenantA);
        var parent = new AppUser { Email = $"fees-{Guid.NewGuid():N}@test.local", Name = "Fiona Fees" };
        owner.Users.Add(parent);
        owner.Memberships.Add(new Membership { TenantId = fx.TenantA, UserId = parent.Id, Role = Role.Parent });

        var subjectId = await fx.SubjectIdAsync(fx.TenantA);
        ClassSeries Class(string title, int price)
        {
            var s = new ClassSeries
            {
                TenantId = fx.TenantA, Title = title, SubjectId = subjectId, YearLevel = 5, TeacherId = teacher.Id, Capacity = 5, PriceCents = price,
                PriceNote = "per term", DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(15, 0),
                StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 1)
            };
            owner.ClassSeries.Add(s);
            return s;
        }
        Enrolment Kid(string name, ClassSeries c)
        {
            var st = new Student { TenantId = fx.TenantA, FirstName = name };
            owner.Students.Add(st);
            owner.StudentGuardians.Add(new StudentGuardian { TenantId = fx.TenantA, StudentId = st.Id, UserId = parent.Id });
            var e = new Enrolment { TenantId = fx.TenantA, StudentId = st.Id, SeriesId = c.Id };
            owner.Enrolments.Add(e);
            return e;
        }
        var maths = Kid("Ava", Class("Fee Maths", 42000));
        var english = Kid("Ben", Class("Fee English", 38000));
        await owner.SaveChangesAsync();
        return new(parent.Id, maths.Id, english.Id);
    }

    private async Task<T> AsOwner<T>(Func<FeeService, Task<T>> action)
    {
        await using var scope = fx.Scope(fx.TenantA, role: Role.Owner);
        return await action(scope.ServiceProvider.GetRequiredService<FeeService>());
    }

    private async Task<FamilyFeesDto> Family(Guid parentId)
        => (await AsOwner(s => s.GetAsync(default)))!.Families.Single(f => f.UserId == parentId);

    [SkippableFact]
    public async Task Unpaid_family_shows_each_child_class_and_amount_outstanding()
    {
        fx.RequireDocker();
        var a = await Arrange();
        var f = await Family(a.ParentId);

        Assert.Equal("owing", f.Status);
        Assert.Equal(80000, f.OutstandingCents);
        Assert.Equal(2, f.Lines.Count);
        Assert.Contains(f.Lines, l => l.StudentName == "Ava" && l.ClassTitle == "Fee Maths" && l.OutstandingCents == 42000);
        Assert.Contains(f.Lines, l => l.StudentName == "Ben" && l.ClassTitle == "Fee English" && l.OutstandingCents == 38000);
    }

    [SkippableFact]
    public async Task Paying_every_class_turns_the_family_green_and_undo_reverts_it()
    {
        fx.RequireDocker();
        var a = await Arrange();

        var partial = await AsOwner(s => s.RecordPaymentAsync(a.MathsEnrolment, 20000, "cash", default));
        Assert.Equal(Outcome.Ok, partial.Outcome);
        Assert.Equal(22000, (await Family(a.ParentId)).Lines.Single(l => l.EnrolmentId == a.MathsEnrolment).OutstandingCents);

        Assert.Equal(Outcome.Ok, (await AsOwner(s => s.RecordPaymentAsync(a.MathsEnrolment, null, null, default))).Outcome);
        Assert.Equal(Outcome.Ok, (await AsOwner(s => s.RecordPaymentAsync(a.EnglishEnrolment, null, null, default))).Outcome);
        var paid = await Family(a.ParentId);
        Assert.Equal("paid", paid.Status);
        Assert.Equal(0, paid.OutstandingCents);
        Assert.Equal(80000, paid.PaidCents);

        // Cannot pay more than is owed.
        Assert.Equal(Outcome.Conflict, (await AsOwner(s => s.RecordPaymentAsync(a.MathsEnrolment, 100, null, default))).Outcome);

        var last = paid.Lines.Single(l => l.EnrolmentId == a.EnglishEnrolment).LastPaymentId!.Value;
        Assert.Equal(Outcome.Ok, (await AsOwner(s => s.UndoPaymentAsync(last, default))).Outcome);
        var undone = await Family(a.ParentId);
        Assert.Equal("owing", undone.Status);
        Assert.Equal(38000, undone.OutstandingCents);
    }

    [SkippableFact]
    public async Task Overpaying_is_refused()
    {
        fx.RequireDocker();
        var a = await Arrange();
        var r = await AsOwner(s => s.RecordPaymentAsync(a.MathsEnrolment, 50000, null, default));
        Assert.Equal(Outcome.Invalid, r.Outcome);
        Assert.Equal(80000, (await Family(a.ParentId)).OutstandingCents);
    }

    [SkippableFact]
    public async Task Reminder_lists_children_classes_and_amounts_and_is_limited_to_once_a_day()
    {
        fx.RequireDocker();
        var a = await Arrange();
        await AsOwner(s => s.RecordPaymentAsync(a.EnglishEnrolment, null, null, default));   // English paid, Maths owing

        var (result, email) = await AsOwner(s => s.RemindAsync(a.ParentId, default));
        Assert.Equal(Outcome.Ok, result.Outcome);
        Assert.NotNull(email);
        Assert.StartsWith("fees-", email.To);
        Assert.Contains("Hi Fiona", email.Body);
        Assert.Contains("Ava, Fee Maths: $420", email.Body);
        Assert.DoesNotContain("Fee English", email.Body);              // paid classes are not mentioned
        Assert.Contains("Total outstanding: $420", email.Body);

        await using (var owner = fx.OwnerDb())
        {
            var alert = await owner.Notifications.IgnoreQueryFilters().SingleAsync(n => n.UserId == a.ParentId && n.Type == "fee_reminder");
            Assert.Contains("Ava, Fee Maths: $420", alert.Body);
        }
        Assert.NotNull((await Family(a.ParentId)).LastRemindedAt);

        // A second reminder the same day is refused; after 24 hours it is allowed again.
        Assert.Equal(Outcome.Conflict, (await AsOwner(s => s.RemindAsync(a.ParentId, default))).Result.Outcome);
        fx.Clock.Now = fx.Clock.Now.AddHours(25);
        Assert.Equal(Outcome.Ok, (await AsOwner(s => s.RemindAsync(a.ParentId, default))).Result.Outcome);
    }

    [SkippableFact]
    public async Task No_reminder_when_nothing_is_owed()
    {
        fx.RequireDocker();
        var a = await Arrange();
        await AsOwner(s => s.RecordPaymentAsync(a.MathsEnrolment, null, null, default));
        await AsOwner(s => s.RecordPaymentAsync(a.EnglishEnrolment, null, null, default));
        var (result, email) = await AsOwner(s => s.RemindAsync(a.ParentId, default));
        Assert.Equal(Outcome.Conflict, result.Outcome);
        Assert.Null(email);
    }

    [SkippableFact]
    public async Task Parents_cannot_see_fees_record_payments_or_send_reminders()
    {
        fx.RequireDocker();
        var a = await Arrange();
        await using var scope = fx.Scope(fx.TenantA, a.ParentId, Role.Parent);
        var svc = scope.ServiceProvider.GetRequiredService<FeeService>();

        Assert.Null(await svc.GetAsync(default));
        Assert.Equal(Outcome.Forbidden, (await svc.RecordPaymentAsync(a.MathsEnrolment, null, null, default)).Outcome);
        Assert.Equal(Outcome.Forbidden, (await svc.RemindAsync(a.ParentId, default)).Result.Outcome);
        Assert.Equal(80000, (await Family(a.ParentId)).OutstandingCents);
    }
}
