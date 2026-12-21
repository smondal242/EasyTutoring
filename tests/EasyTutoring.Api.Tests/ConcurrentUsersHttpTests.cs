using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using EasyTutoring.Api.Auth;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit.Abstractions;

namespace EasyTutoring.Api.Tests;

/// <summary>
/// 1000 people use the real API at the same moment: owners, teachers and parents of two centres, plus platform admins.
/// Every one signs in through /api/auth/verify (with a link token written straight to the database, so no email is
/// needed), then opens the pages their role uses and probes things they must not see. Checks, under full concurrency:
/// nobody gets data from the other centre or from another family, out-of-bounds calls are 404, and nothing returns 5xx.
/// This is the test that would catch the per-connection tenant setting (app.tenant_id) leaking between pooled connections.
/// Latency figures are printed, not asserted: they depend on the machine.
/// </summary>
[Collection("db")]
public class ConcurrentUsersHttpTests(DbFixture fx, ITestOutputHelper output)
{
    private const int OwnersPerCentre = 4, TeachersPerCentre = 46, ParentsPerCentre = 449, PlatformAdmins = 2;   // 998 + 2 = 1000 users

    private enum Kind { Owner, Teacher, Parent, Platform }

    private sealed record Centre(char Key, Guid Id, string Slug, string Prefix)
    {
        public List<Guid> ClassIds { get; } = [];
        public Dictionary<Guid, List<string>> StudentsByClass { get; } = [];
    }

    private sealed record User(Kind Kind, Centre? Centre, string Token)
    {
        public string? ChildMarker { get; init; }
        public Guid? OwnClassId { get; init; }
        public string? OwnClassMarker { get; init; }
        public Guid? SomeoneElsesClassId { get; init; }
    }

    private sealed record Call(Kind Kind, string Path, int Status, double Ms, string? Problem);

    [SkippableFact]
    public async Task A_thousand_users_at_once_each_see_only_their_own_centre_and_family()
    {
        fx.RequireDocker();
        var run = Guid.NewGuid().ToString("N")[..6];
        var (a, b, users) = await BuildWorldAsync(run);
        Assert.Equal(1000, users.Count);

        // The real API in-process, against the test database as the restricted app role (RLS on). The pool is capped
        // below Postgres' default 100 connections, so 1000 users really do queue for connections, as in production.
        var appCs = new NpgsqlConnectionStringBuilder(fx.AppCs) { MaxPoolSize = 60, Timeout = 60 }.ConnectionString;
        try { await RunAsync(appCs, a, b, users); }
        finally
        {
            // Idle pooled connections outlive the host; release them so the next test has Postgres' slots back.
            await using var conn = new NpgsqlConnection(appCs);
            NpgsqlConnection.ClearPool(conn);
        }
    }

    private async Task RunAsync(string appCs, Centre a, Centre b, List<User> users)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(h =>
        {
            h.UseSetting("ConnectionStrings:Default", appCs);
            h.UseSetting("Waitlist:ExpiryJobEnabled", "false");
            h.UseSetting("Smtp:Host", "");
            h.UseSetting("RateLimiting:AuthPerMinute", "100000");      // every in-process client shares one "IP"
            h.UseSetting("RateLimiting:PlatformPerMinute", "100000");
        });
        _ = factory.Server;   // start the host before the clock starts

        var calls = new List<Call>(); var sync = new object();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clock = Stopwatch.StartNew();
        var sessions = users.Select(async u =>
        {
            using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
            await start.Task;
            foreach (var c in await SessionAsync(http, u, a, b))
                lock (sync) calls.Add(c);
        }).ToList();
        clock.Restart();
        start.SetResult();
        await Task.WhenAll(sessions);
        var elapsed = clock.Elapsed;

        Report(calls, elapsed);
        var errors = calls.Where(c => c.Status >= 500).ToList();
        Assert.True(errors.Count == 0, $"{errors.Count} server errors, e.g. {string.Join("; ", errors.Take(5).Select(e => $"{e.Path} {e.Status}"))}");
        var problems = calls.Where(c => c.Problem is not null).ToList();
        Assert.True(problems.Count == 0, $"{problems.Count} problems:{Environment.NewLine}" +
            string.Join(Environment.NewLine, problems.Take(15).Select(p => $"{p.Kind} {p.Path} -> {p.Status}: {p.Problem}")));
        Assert.Equal(users.Count, calls.Count(c => c.Path.StartsWith("/api/auth/verify") && c.Status == 302));
    }

    // ---------------------------------------------------------------- one person's visit

    private static async Task<List<Call>> SessionAsync(HttpClient http, User u, Centre a, Centre b)
    {
        var calls = new List<Call>();
        async Task<string?> Get(string path, int expect, Func<string, string?>? check = null)
        {
            var sw = Stopwatch.StartNew();
            string? problem = null; var status = 0; string? body = null;
            try
            {
                using var res = await http.GetAsync(path);
                status = (int)res.StatusCode;
                body = await res.Content.ReadAsStringAsync();
                if (status != expect) problem = $"expected {expect}" + (status == 302 ? $" (redirect to {res.Headers.Location})" : "");
                else if (check is not null) problem = check(body);
            }
            catch (Exception ex) { status = 599; problem = ex.GetType().Name + ": " + ex.Message; }
            calls.Add(new Call(u.Kind, Normalise(path), status, sw.Elapsed.TotalMilliseconds, problem));
            return problem is null ? body : null;
        }

        // Sign in exactly like the emailed link does; the cookie lands in this client's jar.
        await Get($"/api/auth/verify?token={u.Token}", 302);
        await Get("/api/me", 200, body => CheckMe(body, u));

        if (u.Kind == Kind.Platform)
        {
            await Get("/api/platform/centres", 200, NoPersonalData);
            await Get("/api/platform/audit", 200, NoPersonalData);
            await Get($"/api/centre/{a.Slug}/classes", 404);           // a platform admin holds no centre membership
            await Get($"/api/centre/{b.Slug}/students", 404);
            return calls;
        }

        var me = u.Centre!; var other = me == a ? b : a;
        var c = $"/api/centre/{me.Slug}";
        string? OnlyMine(string body) => body.Contains(other.Prefix) ? $"contains {other.Prefix} data from the other centre" : null;

        switch (u.Kind)
        {
            case Kind.Owner:
                await Get($"{c}/students", 200, OnlyMine);
                await Get($"{c}/classes", 200, OnlyMine);
                await Get($"{c}/fees", 200, OnlyMine);
                await Get($"{c}/analytics/summary", 200, OnlyMine);
                await Get($"{c}/teach/overview", 200, OnlyMine);
                break;

            case Kind.Teacher:
                await Get($"{c}/teach/overview", 200, body => OnlyMine(body)
                    ?? OnlyTheseMatch(body, me.Prefix + "C", [u.OwnClassMarker!], "another teacher's class"));
                await Get($"{c}/teach/classes/{u.OwnClassId}", 200, body => OnlyMine(body)
                    ?? OnlyTheseMatch(body, me.Prefix + "S", me.StudentsByClass[u.OwnClassId!.Value], "a student from another class"));
                await Get($"{c}/teach/classes/{u.SomeoneElsesClassId}", 404);     // another teacher's class in the same centre
                await Get($"{c}/fees", 403);                                         // owner-only area
                break;

            case Kind.Parent:
                string? MyFamilyOnly(string body) => OnlyMine(body)
                    ?? OnlyTheseMatch(body, me.Prefix + "S", [u.ChildMarker!], "another family's child");
                await Get($"{c}/students", 200, body => MyFamilyOnly(body) ?? (body.Contains(u.ChildMarker!) ? null : "own child missing"));
                await Get($"{c}/classes", 200, MyFamilyOnly);
                await Get($"{c}/learning", 200, body => MyFamilyOnly(body) ?? (body.Contains(u.ChildMarker!) ? null : "own child missing"));
                await Get($"{c}/notifications", 200, MyFamilyOnly);
                await Get($"{c}/teach/overview", 403);                               // parents never get the teacher area
                break;
        }

        await Get($"/api/centre/{other.Slug}/classes", 404);                         // not a member of the other centre
        return calls;
    }

    private static string? CheckMe(string body, User u)
    {
        using var doc = JsonDocument.Parse(body);
        var slugs = doc.RootElement.GetProperty("tenants").EnumerateArray().Select(t => t.GetProperty("slug").GetString()).ToList();
        var admin = doc.RootElement.GetProperty("isPlatformAdmin").GetBoolean();
        if (u.Kind == Kind.Platform) return slugs.Count == 0 && admin ? null : $"platform admin sees centres [{string.Join(",", slugs)}]";
        return slugs.Count == 1 && slugs[0] == u.Centre!.Slug && !admin ? null : $"/me shows [{string.Join(",", slugs)}], admin={admin}";
    }

    /// <summary>The platform area shows counts only: no student, parent, teacher or class names.</summary>
    private static string? NoPersonalData(string body)
        => Regex.IsMatch(body, @"I[0-9a-f]{6}[AB](S|P|T|C)\d") ? "contains a student, parent, teacher or class name" : null;

    /// <summary>Every marker starting with <paramref name="prefix"/> in the body must be one of <paramref name="allowed"/>.</summary>
    private static string? OnlyTheseMatch(string body, string prefix, IReadOnlyCollection<string> allowed, string what)
    {
        var found = Regex.Matches(body, Regex.Escape(prefix) + @"\d+").Select(m => m.Value).Distinct().ToList();
        var extra = found.Where(f => !allowed.Contains(f)).ToList();
        return extra.Count == 0 ? null : $"shows {what}: {string.Join(", ", extra.Take(3))}";
    }

    private static string Normalise(string path)
        => Regex.Replace(Regex.Replace(path, @"token=[^&]+", "token=…"), @"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", "{id}");

    private void Report(List<Call> calls, TimeSpan elapsed)
    {
        output.WriteLine($"{calls.Count} requests from 1000 users in {elapsed.TotalSeconds:0.0}s ({calls.Count / elapsed.TotalSeconds:0} per second)");
        output.WriteLine($"{"endpoint",-48} {"n",5} {"p50",7} {"p95",7} {"p99",7} {"max",7}  (ms)");
        foreach (var g in calls.GroupBy(c => c.Path.Replace("sunrise-tutoring", "{slug}").Replace("bright-minds", "{slug}")).OrderBy(g => g.Key))
        {
            var ms = g.Select(c => c.Ms).OrderBy(x => x).ToList();
            double P(double q) => ms[Math.Min(ms.Count - 1, (int)Math.Ceiling(q * ms.Count) - 1)];
            output.WriteLine($"{g.Key,-48} {ms.Count,5} {P(.5),7:0} {P(.95),7:0} {P(.99),7:0} {ms[^1],7:0}");
        }
        foreach (var g in calls.GroupBy(c => c.Status).OrderBy(g => g.Key)) output.WriteLine($"HTTP {g.Key}: {g.Count()}");
    }

    // ---------------------------------------------------------------- test data

    /// <summary>
    /// Two centres (the seeded tenants), each with owners, teachers with one class each, and parents with one child
    /// enrolled in one of those classes. Names carry a per-run marker (I + run + centre letter + S/P/T/C/O + number),
    /// so any response can be scanned for data that should not be there.
    /// </summary>
    private async Task<(Centre A, Centre B, List<User> Users)> BuildWorldAsync(string run)
    {
        await using var db = fx.OwnerDb();
        var slugs = await db.Tenants.Where(t => t.Id == fx.TenantA || t.Id == fx.TenantB).ToDictionaryAsync(t => t.Id, t => t.Slug);
        var a = new Centre('A', fx.TenantA, slugs[fx.TenantA], $"I{run}A");
        var b = new Centre('B', fx.TenantB, slugs[fx.TenantB], $"I{run}B");
        var users = new List<User>();
        var expires = DateTimeOffset.UtcNow.AddHours(2);

        string NewLogin(Guid userId)
        {
            var token = Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray());
            db.LoginTokens.Add(new LoginToken { UserId = userId, TokenHash = MagicLinkService.Hash(token), ExpiresAt = expires });
            return token;
        }
        AppUser NewUser(string name) { var x = new AppUser { Email = $"{name.Replace(' ', '.').ToLowerInvariant()}@load.test", Name = name }; db.Users.Add(x); return x; }

        foreach (var centre in new[] { a, b })
        {
            var subjectId = await fx.SubjectIdAsync(centre.Id, "Load");
            for (var i = 0; i < OwnersPerCentre; i++)
            {
                var o = NewUser($"{centre.Prefix}O{i}");
                db.Memberships.Add(new Membership { TenantId = centre.Id, UserId = o.Id, Role = Role.Owner });
                users.Add(new User(Kind.Owner, centre, NewLogin(o.Id)));
            }
            var teacherUsers = new List<(AppUser U, Guid ClassId, string Marker)>();
            for (var i = 0; i < TeachersPerCentre; i++)
            {
                var tu = NewUser($"{centre.Prefix}T{i:00}");
                db.Memberships.Add(new Membership { TenantId = centre.Id, UserId = tu.Id, Role = Role.Teacher });
                var teacher = new Teacher { TenantId = centre.Id, Name = tu.Name, UserId = tu.Id };
                db.Teachers.Add(teacher);
                var marker = $"{centre.Prefix}C{i:00}";
                var cls = new ClassSeries
                {
                    TenantId = centre.Id, Title = marker, SubjectId = subjectId, YearLevel = 5, TeacherId = teacher.Id, Capacity = 20,
                    PriceCents = 30000, DayOfWeek = (DayOfWeek)(i % 7), StartTime = new TimeOnly(15, 0),
                    StartDate = new DateOnly(2027, 2, 1), EndDate = new DateOnly(2027, 4, 1)
                };
                db.ClassSeries.Add(cls);
                centre.ClassIds.Add(cls.Id); centre.StudentsByClass[cls.Id] = [];
                teacherUsers.Add((tu, cls.Id, marker));
            }
            for (var i = 0; i < TeachersPerCentre; i++)
            {
                var (tu, classId, marker) = teacherUsers[i];
                users.Add(new User(Kind.Teacher, centre, NewLogin(tu.Id))
                {
                    OwnClassId = classId, OwnClassMarker = marker, SomeoneElsesClassId = centre.ClassIds[(i + 1) % TeachersPerCentre]
                });
            }
            for (var i = 0; i < ParentsPerCentre; i++)
            {
                var p = NewUser($"{centre.Prefix}P{i:000} Parent");
                db.Memberships.Add(new Membership { TenantId = centre.Id, UserId = p.Id, Role = Role.Parent });
                var childMarker = $"{centre.Prefix}S{i:000}";
                var child = new Student { TenantId = centre.Id, FirstName = childMarker, YearLevel = "Year 5" };
                db.Students.Add(child);
                db.StudentGuardians.Add(new StudentGuardian { TenantId = centre.Id, StudentId = child.Id, UserId = p.Id });
                var classId = centre.ClassIds[i % TeachersPerCentre];
                db.Enrolments.Add(new Enrolment { TenantId = centre.Id, StudentId = child.Id, SeriesId = classId });
                centre.StudentsByClass[classId].Add(childMarker);
                users.Add(new User(Kind.Parent, centre, NewLogin(p.Id)) { ChildMarker = childMarker });
            }
        }
        for (var i = 0; i < PlatformAdmins; i++)
        {
            var admin = NewUser($"I{run}X{i}");
            db.PlatformAdmins.Add(new PlatformAdmin { UserId = admin.Id });
            users.Add(new User(Kind.Platform, null, NewLogin(admin.Id)));
        }
        await db.SaveChangesAsync();

        // Shuffle so the four roles and both centres arrive interleaved, not in blocks.
        return (a, b, users.OrderBy(_ => Random.Shared.Next()).ToList());
    }
}
