using System.Security.Claims;
using System.Text.Json;
using EasyTutoring.Api.Platform;
using EasyTutoring.Api.Services;
using EasyTutoring.Api.Tenancy;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EasyTutoring.Api.Tests;

/// <summary>
/// The platform area (for whoever runs EasyTutoring): creating centres and owners, and the privacy guarantee that it
/// only ever sees counts and never a centre's people or their data.
/// </summary>
[Collection("db")]
public class PlatformTests(DbFixture fx)
{
    private static string Uniq() => Guid.NewGuid().ToString("N")[..8];
    private static HttpRequest Req() => new DefaultHttpContext().Request;

    private async Task<Guid> MakeUser(string? email = null)
    {
        await using var db = fx.OwnerDb();
        var u = new AppUser { Email = email ?? $"user-{Uniq()}@test.test", Name = "Test User" };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return u.Id;
    }

    private async Task<Guid> MakeAdmin()
    {
        var id = await MakeUser($"admin-{Uniq()}@test.test");
        await using var db = fx.OwnerDb();
        db.PlatformAdmins.Add(new PlatformAdmin { UserId = id });
        await db.SaveChangesAsync();
        return id;
    }

    private static CreateCentreDto NewCentre(string? email = null, string? slug = null)
    {
        var u = Uniq();
        return new CreateCentreDto($"Test Centre {u}", slug ?? $"tc-{u}", "Olive Owner", email ?? $"owner-{u}@test.test");
    }

    // ---------- Counts only ----------

    [SkippableFact]
    public async Task Stats_function_returns_only_counts_and_the_app_role_still_cannot_read_tenant_tables()
    {
        fx.RequireDocker();
        await using var conn = new NpgsqlConnection(fx.AppCs);   // restricted role, no tenant set
        await conn.OpenAsync();

        await using (var direct = new NpgsqlCommand("SELECT count(*) FROM students", conn))
            Assert.Equal(0L, (long)(await direct.ExecuteScalarAsync())!);   // RLS still fails closed

        await using var cmd = new NpgsqlCommand("SELECT * FROM platform_centre_stats()", conn);
        await using var r = await cmd.ExecuteReaderAsync();
        var columns = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToArray();
        // The whole privacy guarantee: nothing but a centre id, counts and a date can come out of this function.
        Assert.Equal(["centre_id", "teachers", "students", "families", "active_classes", "last_activity"], columns);

        var rows = new Dictionary<Guid, (long Teachers, long Students, long Families, long Classes)>();
        while (await r.ReadAsync()) rows[r.GetGuid(0)] = (r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4));
        await r.CloseAsync();

        await using var owner = fx.OwnerDb();
        var expected = (
            Teachers: await owner.Teachers.IgnoreQueryFilters().LongCountAsync(t => t.TenantId == fx.TenantA),
            Students: await owner.Students.IgnoreQueryFilters().LongCountAsync(s => s.TenantId == fx.TenantA),
            Families: await owner.Memberships.LongCountAsync(m => m.TenantId == fx.TenantA && m.Role == Role.Parent),
            Classes: await owner.ClassSeries.IgnoreQueryFilters().LongCountAsync(c => c.TenantId == fx.TenantA && c.Status == ClassStatus.Active));
        Assert.True(rows.ContainsKey(fx.TenantA) && rows.ContainsKey(fx.TenantB));
        Assert.Equal(expected, rows[fx.TenantA]);
    }

    [SkippableFact]
    public async Task Centre_list_has_counts_and_owner_contact_but_no_student_teacher_or_parent_details()
    {
        fx.RequireDocker();
        await using var scope = fx.NoTenantScope();
        var list = await scope.ServiceProvider.GetRequiredService<PlatformService>().ListCentresAsync(default);

        var sunrise = list.Single(c => c.Id == fx.TenantA);
        Assert.True(sunrise.Teachers > 0 && sunrise.Students > 0 && sunrise.ActiveClasses > 0);
        Assert.Contains(sunrise.Owners, o => o.Email == "owner@sunrise.test");   // the owner is the one contact the platform needs

        // Regression guard: whatever is added to the summary later, none of the seeded people may leak into it.
        var json = JsonSerializer.Serialize(list);
        foreach (var secret in new[] { "Mia", "Leo", "Zoe", "Ms Chen", "Mr Patel", "Priya", "parent1@sunrise.test", "teacher1@sunrise.test", "Peanut" })
            Assert.DoesNotContain(secret, json);
    }

    // ---------- Creating centres and owners ----------

    [SkippableFact]
    public async Task Creating_a_centre_makes_the_tenant_the_owner_membership_and_an_audit_entry()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        var dto = NewCentre();
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();

        var result = await svc.CreateCentreAsync(dto, admin, Req(), includeDevLink: true, default);

        Assert.Equal(PlatformOutcome.Ok, result.Outcome);
        Assert.False(string.IsNullOrEmpty(result.DevLink));
        await using var db = fx.OwnerDb();
        var tenant = await db.Tenants.SingleAsync(t => t.Slug == dto.Slug);
        var ownerUser = await db.Users.SingleAsync(u => u.Email == dto.OwnerEmail.ToLowerInvariant());
        Assert.Contains(await db.Memberships.Where(m => m.TenantId == tenant.Id).ToListAsync(), m => m.UserId == ownerUser.Id && m.Role == Role.Owner);
        var audit = await db.PlatformAudit.SingleAsync(a => a.CentreId == tenant.Id);
        Assert.Equal(("centre.created", admin), (audit.Action, audit.ActorUserId));
    }

    [SkippableFact]
    public async Task The_dev_link_is_only_returned_when_asked_for()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        await using var scope = fx.NoTenantScope();
        var result = await scope.ServiceProvider.GetRequiredService<PlatformService>()
            .CreateCentreAsync(NewCentre(), admin, Req(), includeDevLink: false, default);
        Assert.Equal(PlatformOutcome.Ok, result.Outcome);
        Assert.Null(result.DevLink);   // production responses never carry a working sign-in link
    }

    [SkippableFact]
    public async Task A_blank_slug_is_derived_from_the_name()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        var u = Uniq();
        await using var scope = fx.NoTenantScope();
        var result = await scope.ServiceProvider.GetRequiredService<PlatformService>()
            .CreateCentreAsync(new CreateCentreDto($"Young Minds {u}", "  ", "Olive", $"o-{u}@test.test"), admin, Req(), false, default);
        Assert.Equal(PlatformOutcome.Ok, result.Outcome);
        await using var db = fx.OwnerDb();
        Assert.True(await db.Tenants.AnyAsync(t => t.Slug == $"young-minds-{u}"));
    }

    [SkippableFact]
    public async Task Bad_input_is_rejected_and_creates_nothing()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var good = NewCentre();

        foreach (var bad in new[]
                 {
                     good with { Slug = "login" },                 // reserved: would shadow a route
                     good with { Slug = "platform" },
                     good with { Slug = "Has Spaces" },
                     good with { Slug = "ab" },
                     good with { Name = "  " },
                     good with { OwnerName = "" },
                     good with { OwnerEmail = "not-an-email" },
                 })
            Assert.Equal(PlatformOutcome.Invalid, (await svc.CreateCentreAsync(bad, admin, Req(), false, default)).Outcome);

        await using var db = fx.OwnerDb();
        Assert.False(await db.Tenants.AnyAsync(t => t.Slug == good.Slug));
        Assert.False(await db.Users.AnyAsync(u => u.Email == good.OwnerEmail));
    }

    [SkippableFact]
    public async Task A_taken_slug_is_a_conflict_in_any_letter_case()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var first = NewCentre();
        Assert.Equal(PlatformOutcome.Ok, (await svc.CreateCentreAsync(first, admin, Req(), false, default)).Outcome);

        var again = NewCentre() with { Slug = first.Slug!.ToUpperInvariant() };
        Assert.Equal(PlatformOutcome.Conflict, (await svc.CreateCentreAsync(again, admin, Req(), false, default)).Outcome);
    }

    [SkippableFact]
    public async Task An_existing_login_becomes_owner_of_a_second_centre_without_a_duplicate_user()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        var email = $"twice-{Uniq()}@test.test";
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();

        Assert.Equal(PlatformOutcome.Ok, (await svc.CreateCentreAsync(NewCentre(email), admin, Req(), false, default)).Outcome);
        Assert.Equal(PlatformOutcome.Ok, (await svc.CreateCentreAsync(NewCentre(email), admin, Req(), false, default)).Outcome);

        await using var db = fx.OwnerDb();
        var user = await db.Users.SingleAsync(u => u.Email == email);
        Assert.Equal(2, await db.Memberships.CountAsync(m => m.UserId == user.Id && m.Role == Role.Owner));
    }

    [SkippableFact]
    public async Task Adding_an_owner_works_once_and_refuses_staff_and_parents_of_that_centre()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var created = await svc.CreateCentreAsync(NewCentre(), admin, Req(), false, default);
        var centre = created.Id!.Value;

        var partner = new AddOwnerDto("Pat Partner", $"partner-{Uniq()}@test.test");
        Assert.Equal(PlatformOutcome.Ok, (await svc.AddOwnerAsync(centre, partner, admin, Req(), false, default)).Outcome);
        Assert.Equal(PlatformOutcome.Conflict, (await svc.AddOwnerAsync(centre, partner, admin, Req(), false, default)).Outcome);   // already an owner

        // A parent at Sunrise cannot be quietly promoted to its owner.
        Assert.Equal(PlatformOutcome.Conflict,
            (await svc.AddOwnerAsync(fx.TenantA, new AddOwnerDto("Priya", "parent1@sunrise.test"), admin, Req(), false, default)).Outcome);

        Assert.Equal(PlatformOutcome.NotFound, (await svc.AddOwnerAsync(Guid.NewGuid(), partner, admin, Req(), false, default)).Outcome);

        var listed = (await svc.ListCentresAsync(default)).Single(c => c.Id == centre);
        Assert.Equal(2, listed.Owners.Count);
        Assert.Equal((0, 0), (listed.Teachers, listed.Students));   // a new centre starts empty
    }

    [SkippableFact]
    public async Task Resending_the_link_needs_an_owner_and_is_audited()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        await using var scope = fx.NoTenantScope();
        var svc = scope.ServiceProvider.GetRequiredService<PlatformService>();
        var centre = (await svc.CreateCentreAsync(NewCentre(), admin, Req(), false, default)).Id!.Value;

        Assert.Equal(PlatformOutcome.Ok, (await svc.ResendOwnerLinkAsync(centre, admin, Req(), false, default)).Outcome);
        Assert.Equal(PlatformOutcome.NotFound, (await svc.ResendOwnerLinkAsync(Guid.NewGuid(), admin, Req(), false, default)).Outcome);

        Guid ownerless;
        await using (var db = fx.OwnerDb())
        {
            var t = new Tenant { Name = "No owner", Slug = $"no-owner-{Uniq()}" };
            db.Tenants.Add(t);
            await db.SaveChangesAsync();
            ownerless = t.Id;
        }
        Assert.Equal(PlatformOutcome.Conflict, (await svc.ResendOwnerLinkAsync(ownerless, admin, Req(), false, default)).Outcome);

        var recent = await svc.RecentAuditAsync(100, default);
        Assert.Contains(recent, a => a.Action == "centre.owner_link_resent" && a.CentreSlug is not null);
    }

    // ---------- Who may use it ----------

    private async Task<(IResult? Denied, bool NextCalled)> RunPlatformFilter(Guid userId, TimeSpan? signedInAgo)
    {
        var clock = new FakeClock { Now = DateTimeOffset.UtcNow };
        await using var scope = fx.NoTenantScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        if (signedInAgo is { } ago) claims.Add(new(PlatformAdminFilter.AuthTimeClaim, (clock.Now - ago).ToUnixTimeSeconds().ToString()));
        http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        var nextCalled = false;
        var result = await new PlatformAdminFilter(clock).InvokeAsync(new DefaultEndpointFilterInvocationContext(http),
            _ => { nextCalled = true; return ValueTask.FromResult<object?>("next"); });
        return (result as IResult, nextCalled);
    }

    private static int? Status(IResult? r) => (r as IStatusCodeHttpResult)?.StatusCode;

    [SkippableFact]
    public async Task Only_platform_admins_with_a_recent_sign_in_get_through()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        var stranger = await MakeUser();

        Assert.Equal(403, Status((await RunPlatformFilter(stranger, TimeSpan.FromMinutes(1))).Denied));   // an ordinary user
        Assert.Equal(401, Status((await RunPlatformFilter(admin, null)).Denied));                          // old cookie without a sign-in time
        Assert.Equal(401, Status((await RunPlatformFilter(admin, TimeSpan.FromHours(9))).Denied));         // signed in too long ago

        var (denied, next) = await RunPlatformFilter(admin, TimeSpan.FromHours(1));
        Assert.Null(denied);
        Assert.True(next);
    }

    [SkippableFact]
    public async Task Removing_an_admin_takes_effect_on_their_very_next_request()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();
        Assert.True((await RunPlatformFilter(admin, TimeSpan.FromMinutes(5))).NextCalled);

        await using (var db = fx.OwnerDb())
        {
            db.PlatformAdmins.Remove(await db.PlatformAdmins.SingleAsync(a => a.UserId == admin));
            await db.SaveChangesAsync();
        }
        Assert.Equal(403, Status((await RunPlatformFilter(admin, TimeSpan.FromMinutes(5))).Denied));
    }

    [SkippableFact]
    public async Task A_platform_admin_cannot_open_any_centres_data()
    {
        fx.RequireDocker();
        var admin = await MakeAdmin();   // an admin holds no membership in any centre
        await using var scope = fx.NoTenantScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.RouteValues["slug"] = "sunrise-tutoring";
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, admin.ToString())], "test"));

        var nextCalled = false;
        var result = await new TenantEndpointFilter().InvokeAsync(new DefaultEndpointFilterInvocationContext(http),
            _ => { nextCalled = true; return ValueTask.FromResult<object?>("next"); });

        Assert.False(nextCalled);
        Assert.Equal(404, Status(result as IResult));   // not 403: the centre's existence is not confirmed either
    }
}
