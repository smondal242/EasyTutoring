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
        if (await db.Tenants.AnyAsync(ct))
        {
            await EnsureTeachingDemoAsync(db, ct);   // upgrades databases seeded before teacher logins existed
            await EnsurePlatformAdminAsync(db, ct);
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var termStart = today.AddDays(((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7 + 7);
        var termEnd = termStart.AddDays(7 * 10 - 1);

        await SeedTenantAsync(db, "sunrise-tutoring", "Sunrise Tutoring (Chatswood)", "sunrise", termStart, termEnd, ct);
        await SeedTenantAsync(db, "bright-minds", "Bright Minds Academy (Strathfield)", "brightminds", termStart, termEnd, ct);
        await db.SaveChangesAsync(ct);
        await EnsureTeachingDemoAsync(db, ct);
        await EnsurePlatformAdminAsync(db, ct);
    }

    /// <summary>Demo platform operator (platform@easytutoring.test). Real ones are added with the Migrator's --add-platform-admin.</summary>
    public static async Task EnsurePlatformAdminAsync(AppDbContext db, CancellationToken ct = default)
    {
        const string email = "platform@easytutoring.test";
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null) { user = new AppUser { Email = email, Name = "Platform Admin" }; db.Users.Add(user); }
        if (!await db.PlatformAdmins.AnyAsync(a => a.UserId == user.Id, ct))
            db.PlatformAdmins.Add(new PlatformAdmin { UserId = user.Id });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Idempotent. For the two demo centres: gives Ms Chen and Mr Patel logins (teacher1@ / teacher2@&lt;centre&gt;.test),
    /// adds a sample curriculum to Year 5 Maths and a classroom note for Mia. Skips anything that already exists.
    /// </summary>
    public static async Task EnsureTeachingDemoAsync(AppDbContext db, CancellationToken ct = default)
    {
        var demo = new Dictionary<string, string> { ["sunrise-tutoring"] = "sunrise", ["bright-minds"] = "brightminds" };
        foreach (var (slug, key) in demo)
        {
            var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Slug == slug, ct);
            if (tenant is null) continue;
            var teachers = await db.Teachers.IgnoreQueryFilters().Where(t => t.TenantId == tenant.Id).ToListAsync(ct);

            foreach (var (name, n) in new[] { ("Ms Chen", 1), ("Mr Patel", 2) })
            {
                var teacher = teachers.FirstOrDefault(t => t.Name == name);
                if (teacher is null || teacher.UserId is not null) continue;
                var email = $"teacher{n}@{key}.test";
                var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
                if (user is null) { user = new AppUser { Email = email, Name = name }; db.Users.Add(user); }
                if (!await db.Memberships.AnyAsync(m => m.TenantId == tenant.Id && m.UserId == user.Id, ct))
                    db.Memberships.Add(new Membership { TenantId = tenant.Id, UserId = user.Id, Role = Role.Teacher });
                teacher.UserId = user.Id;
            }

            var chen = teachers.FirstOrDefault(t => t.Name == "Ms Chen");
            var maths5 = await db.ClassSeries.IgnoreQueryFilters()
                .FirstOrDefaultAsync(s => s.TenantId == tenant.Id && s.Title == "Year 5 Maths" && s.Status == ClassStatus.Active, ct);
            if (chen is not null && maths5 is { CurriculumId: null }
                && !await db.Curricula.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenant.Id, ct))
            {
                var c = new Curriculum
                {
                    TenantId = tenant.Id, TeacherId = chen.Id, Title = "Year 5 Maths: Term 1", Subject = "Maths",
                    Description = "Number sense, fractions and early geometry, aligned to the NSW Stage 3 syllabus."
                };
                db.Curricula.Add(c);
                var topics = new[]
                {
                    ("Place value to millions", 1), ("Mental addition and subtraction strategies", 2), ("Multiplication facts and strategies", 3),
                    ("Long division", 4), ("Introducing fractions", 5), ("Equivalent fractions", 6), ("Adding and subtracting fractions", 7),
                    ("Decimals and money", 8), ("Angles and 2D shapes", 9), ("Revision and term test", 10),
                };
                var pos = 1;
                foreach (var (title, week) in topics)
                    db.CurriculumTopics.Add(new CurriculumTopic { TenantId = tenant.Id, CurriculumId = c.Id, Position = pos++, Title = title, PlannedWeek = week });
                maths5.CurriculumId = c.Id;
            }

            var mia = await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.TenantId == tenant.Id && s.FirstName == "Mia", ct);
            if (mia is { Notes: null }) mia.Notes = "Peanut allergy. Wears glasses: sit near the front.";
        }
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

        var venue = new Venue { TenantId = tenant.Id, Name = "Main centre", Address = name.Contains("Strathfield") ? "18 Redmyre Rd, Strathfield NSW 2135" : "Shop 4, 12 Victoria Ave, Chatswood NSW 2067" };
        var room1 = new Room { TenantId = tenant.Id, VenueId = venue.Id, Name = "Room 1", Capacity = 8 };
        db.Venues.Add(venue);
        db.Rooms.AddRange(room1, new Room { TenantId = tenant.Id, VenueId = venue.Id, Name = "Room 2", Capacity = 12 });

        // Every centre starts with the default subject list; the owner manages it from the Subjects page.
        var subjects = SubjectRules.Defaults.ToDictionary(n => n, n => new Subject { TenantId = tenant.Id, Name = n });
        db.Subjects.AddRange(subjects.Values);

        ClassSeries Series(string title, string subject, int year, Teacher teacher, DayOfWeek day, int hour, int capacity, int priceCents)
        {
            var s = new ClassSeries
            {
                TenantId = tenant.Id, Title = title, SubjectId = subjects[subject].Id, YearLevel = year, TeacherId = teacher.Id,
                Capacity = capacity, PriceCents = priceCents, PriceNote = "per term (GST incl.)",
                DayOfWeek = day, StartTime = new TimeOnly(hour, 0), DurationMinutes = 60,
                StartDate = termStart, EndDate = termEnd, RoomId = room1.Id
            };
            db.ClassSeries.Add(s);
            foreach (var (start, end) in SessionGenerator.Generate(day, s.StartTime, s.DurationMinutes,
                         s.StartDate, s.EndDate, tenant.TimeZoneId))
                db.ClassSessions.Add(new ClassSession { TenantId = tenant.Id, SeriesId = s.Id, StartsAt = start, EndsAt = end });
            return s;
        }

        var maths5 = Series("Year 5 Maths", "Maths", 5, t1, DayOfWeek.Tuesday, 16, 2, 42000);   // tiny capacity: easy to fill & test waitlist
        Series("Year 8 Maths", "Maths", 8, t1, DayOfWeek.Thursday, 17, 8, 48000);
        Series("Year 5 English", "English", 5, t2, DayOfWeek.Wednesday, 16, 8, 42000);

        db.Enrolments.Add(new Enrolment { TenantId = tenant.Id, StudentId = mia.Id, SeriesId = maths5.Id });
        db.Enrolments.Add(new Enrolment { TenantId = tenant.Id, StudentId = zoe.Id, SeriesId = maths5.Id });
        _ = leo;
        return Task.CompletedTask;
    }
}
