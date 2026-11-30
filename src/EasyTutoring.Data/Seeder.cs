using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Data;

/// <summary>
/// Development seed: two tenants so tenant isolation can be tried by hand.
/// Must run as the table owner (bypasses RLS). Idempotent.
/// All sign-in emails use the reserved .test domain; sign-in is by emailed link (see Mailpit).
/// </summary>
public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.Tenants.AnyAsync(ct)) return;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var termStart = today.AddDays(((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7 + 7);
        var termEnd = termStart.AddDays(7 * 10 - 1);

        await SeedTenantAsync(db, "sunrise-tutoring", "Sunrise Tutoring (Chatswood)", "sunrise", termStart, termEnd, ct);
        await SeedTenantAsync(db, "bright-minds", "Bright Minds Academy (Strathfield)", "brightminds", termStart, termEnd, ct);
        await db.SaveChangesAsync(ct);
    }

    private static Task SeedTenantAsync(AppDbContext db, string slug, string name, string domainKey,
        DateOnly termStart, DateOnly termEnd, CancellationToken ct)
    {
        var tenant = new Tenant { Name = name, Slug = slug };
        db.Tenants.Add(tenant);

        AppUser User(string email, string display, Role role)
        {
            var u = new AppUser { Email = email, Name = display };
            db.Users.Add(u);
            db.Memberships.Add(new Membership { TenantId = tenant.Id, UserId = u.Id, Role = role });
            return u;
        }

        User($"owner@{domainKey}.test", "Alex Owner", Role.Owner);
        var parent1 = User($"parent1@{domainKey}.test", "Priya Parent", Role.Parent);
        var parent2 = User($"parent2@{domainKey}.test", "Sam Parent", Role.Parent);

        Student Kid(AppUser guardian, string first, string year)
        {
            var s = new Student { TenantId = tenant.Id, FirstName = first, YearLevel = year };
            db.Students.Add(s);
            db.StudentGuardians.Add(new StudentGuardian { TenantId = tenant.Id, StudentId = s.Id, UserId = guardian.Id });
            return s;
        }

        var mia = Kid(parent1, "Mia", "Year 5");
        var leo = Kid(parent1, "Leo", "Year 8");
        var zoe = Kid(parent2, "Zoe", "Year 5");

        Teacher Teach(string n, string bio)
        {
            var t = new Teacher { TenantId = tenant.Id, Name = n, Bio = bio };
            db.Teachers.Add(t);
            return t;
        }

        var t1 = Teach("Ms Chen", "Maths specialist, 12 years experience, former selective-school teacher.");
        var t2 = Teach("Mr Patel", "English and writing coach; HSC marker.");

        ClassSeries Series(string title, string subject, Teacher teacher, DayOfWeek day, int hour, int capacity, int priceCents)
        {
            var s = new ClassSeries
            {
                TenantId = tenant.Id, Title = title, Subject = subject, TeacherId = teacher.Id,
                Capacity = capacity, PriceCents = priceCents, PriceNote = "per term (GST incl.)",
                DayOfWeek = day, StartTime = new TimeOnly(hour, 0), DurationMinutes = 60,
                StartDate = termStart, EndDate = termEnd, Room = "Room 1"
            };
            db.ClassSeries.Add(s);
            foreach (var (start, end) in SessionGenerator.Generate(day, s.StartTime, s.DurationMinutes,
                         s.StartDate, s.EndDate, tenant.TimeZoneId))
                db.ClassSessions.Add(new ClassSession { TenantId = tenant.Id, SeriesId = s.Id, StartsAt = start, EndsAt = end });
            return s;
        }

        var maths5 = Series("Year 5 Maths", "Maths", t1, DayOfWeek.Tuesday, 16, 2, 42000);   // tiny capacity: easy to fill & test waitlist
        Series("Year 8 Maths", "Maths", t1, DayOfWeek.Thursday, 17, 8, 48000);
        Series("Year 5 English", "English", t2, DayOfWeek.Wednesday, 16, 8, 42000);

        db.Enrolments.Add(new Enrolment { TenantId = tenant.Id, StudentId = mia.Id, SeriesId = maths5.Id });
        db.Enrolments.Add(new Enrolment { TenantId = tenant.Id, StudentId = zoe.Id, SeriesId = maths5.Id });
        _ = leo;
        return Task.CompletedTask;
    }
}
