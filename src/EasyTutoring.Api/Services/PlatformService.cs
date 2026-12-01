using System.Data;
using EasyTutoring.Api.Auth;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

public enum PlatformOutcome { Ok, Invalid, Conflict, NotFound }

public sealed record PlatformResult(PlatformOutcome Outcome, string Message, Guid? Id = null, string? DevLink = null);

public record OwnerInfo(Guid UserId, string Name, string Email);

/// <summary>
/// One row per centre for the platform operator. Counts only: there is deliberately no name, email, score or fee of any
/// teacher, parent or student in here (the owner's contact details are the one exception, needed to support them).
/// </summary>
public record CentreSummary(
    Guid Id, string Name, string Slug, DateTimeOffset CreatedAt, List<OwnerInfo> Owners,
    int Teachers, int Students, int Families, int ActiveClasses, DateTimeOffset? LastActivity);

public record AuditItem(Guid Id, DateTimeOffset At, string Actor, string Action, string? CentreName, string? CentreSlug, string? Detail);

/// <summary>
/// The platform operator's tools: create a centre with its first owner, add another owner, resend a sign-in link, see counts.
/// Never reads tenant tables directly (the API role cannot, because of RLS). Cross-centre numbers come only from the
/// platform_centre_stats() database function, which can return nothing but counts.
/// </summary>
public sealed class PlatformService(AppDbContext db, MagicLinkService magicLink, TimeProvider clock)
{
    private const int MaxName = 100;

    public async Task<List<CentreSummary>> ListCentresAsync(CancellationToken ct)
    {
        var tenants = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        var owners = await (from m in db.Memberships.AsNoTracking()
                            where m.Role == Role.Owner
                            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                            orderby u.Name
                            select new { m.TenantId, Owner = new OwnerInfo(u.Id, u.Name, u.Email) }).ToListAsync(ct);
        var stats = await ReadStatsAsync(ct);

        return tenants.Select(t =>
        {
            var s = stats.GetValueOrDefault(t.Id);
            return new CentreSummary(t.Id, t.Name, t.Slug, t.CreatedAt,
                owners.Where(o => o.TenantId == t.Id).Select(o => o.Owner).ToList(),
                s.Teachers, s.Students, s.Families, s.ActiveClasses, s.LastActivity);
        }).ToList();
    }

    private readonly record struct Stats(int Teachers, int Students, int Families, int ActiveClasses, DateTimeOffset? LastActivity);

    private async Task<Dictionary<Guid, Stats>> ReadStatsAsync(CancellationToken ct)
    {
        var result = new Dictionary<Guid, Stats>();
        var conn = db.Database.GetDbConnection();
        var opened = conn.State != ConnectionState.Open;
        if (opened) await conn.OpenAsync(ct);
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT centre_id, teachers, students, families, active_classes, last_activity FROM platform_centre_stats()";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                result[r.GetGuid(0)] = new Stats((int)r.GetInt64(1), (int)r.GetInt64(2), (int)r.GetInt64(3), (int)r.GetInt64(4),
                    r.IsDBNull(5) ? null : r.GetFieldValue<DateTimeOffset>(5));
        }
        finally
        {
            if (opened) await conn.CloseAsync();
        }
        return result;
    }

    /// <summary>Creates the centre and its first owner (reusing the login if that email already exists), then emails a sign-in link.</summary>
    public async Task<PlatformResult> CreateCentreAsync(CreateCentreDto dto, Guid actorId, HttpRequest req, bool includeDevLink, CancellationToken ct)
    {
        var name = (dto.Name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaxName) return Invalid($"Centre name is required (up to {MaxName} characters).");

        var slug = SlugRules.Normalise(string.IsNullOrWhiteSpace(dto.Slug) ? SlugRules.FromName(name) : dto.Slug);
        if (SlugRules.Validate(slug) is { } slugError) return Invalid(slugError);

        if (CheckOwner(dto.OwnerName, dto.OwnerEmail, out var ownerName, out var email) is { } bad) return bad;

        if (await db.Tenants.AnyAsync(t => t.Slug == slug, ct)) return Conflict("That web address is already taken.");

        var user = await FindOrCreateUserAsync(email, ownerName, ct);
        var tenant = new Tenant { Name = name, Slug = slug };
        db.Tenants.Add(tenant);
        db.Memberships.Add(new Membership { TenantId = tenant.Id, UserId = user.Id, Role = Role.Owner });
        Audit(actorId, "centre.created", tenant.Id, $"{slug}; owner {email}");
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Conflict("That web address is already taken."); }   // lost a race on the unique slug

        var link = await magicLink.SendAsync(email, req, ct);
        return new PlatformResult(PlatformOutcome.Ok, $"{name} created. A sign-in link was sent to {email}.", tenant.Id, includeDevLink ? link : null);
    }

    /// <summary>Adds another owner to an existing centre (for example a business partner or a replacement).</summary>
    public async Task<PlatformResult> AddOwnerAsync(Guid centreId, AddOwnerDto dto, Guid actorId, HttpRequest req, bool includeDevLink, CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == centreId, ct);
        if (tenant is null) return new PlatformResult(PlatformOutcome.NotFound, "Centre not found.");
        if (CheckOwner(dto.Name, dto.Email, out var ownerName, out var email) is { } bad) return bad;

        var user = await FindOrCreateUserAsync(email, ownerName, ct);
        var existing = await db.Memberships.FirstOrDefaultAsync(m => m.TenantId == centreId && m.UserId == user.Id, ct);
        if (existing is { Role: Role.Owner }) return Conflict("That person is already an owner of this centre.");
        if (existing is not null) return Conflict("That email already belongs to a teacher or parent at this centre. Use a different email.");

        db.Memberships.Add(new Membership { TenantId = centreId, UserId = user.Id, Role = Role.Owner });
        Audit(actorId, "centre.owner_added", centreId, $"owner {email}");
        await db.SaveChangesAsync(ct);

        var link = await magicLink.SendAsync(email, req, ct);
        return new PlatformResult(PlatformOutcome.Ok, $"{ownerName} is now an owner of {tenant.Name}. A sign-in link was sent to {email}.", centreId, includeDevLink ? link : null);
    }

    /// <summary>Sends a fresh sign-in link to every owner of the centre (for an owner who lost or never got theirs).</summary>
    public async Task<PlatformResult> ResendOwnerLinkAsync(Guid centreId, Guid actorId, HttpRequest req, bool includeDevLink, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == centreId, ct);
        if (tenant is null) return new PlatformResult(PlatformOutcome.NotFound, "Centre not found.");
        var emails = await (from m in db.Memberships.AsNoTracking()
                            where m.TenantId == centreId && m.Role == Role.Owner
                            join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                            select u.Email).ToListAsync(ct);
        if (emails.Count == 0) return Conflict("This centre has no owner yet. Add one first.");

        string? last = null;
        foreach (var e in emails) last = await magicLink.SendAsync(e, req, ct);
        Audit(actorId, "centre.owner_link_resent", centreId, null);
        await db.SaveChangesAsync(ct);
        return new PlatformResult(PlatformOutcome.Ok, $"Sign-in link sent to {string.Join(", ", emails)}.", centreId, includeDevLink ? last : null);
    }

    public async Task<List<AuditItem>> RecentAuditAsync(int limit, CancellationToken ct)
        => await (from a in db.PlatformAudit.AsNoTracking()
                  join u in db.Users.AsNoTracking() on a.ActorUserId equals u.Id
                  join t in db.Tenants.AsNoTracking() on a.CentreId equals t.Id into tenants
                  from t in tenants.DefaultIfEmpty()
                  orderby a.At descending
                  select new AuditItem(a.Id, a.At, u.Name, a.Action, t != null ? t.Name : null, t != null ? t.Slug : null, a.Detail))
            .Take(Math.Clamp(limit, 1, 100)).ToListAsync(ct);

    // ---------- helpers ----------

    private void Audit(Guid actorId, string action, Guid? centreId, string? detail)
        => db.PlatformAudit.Add(new PlatformAuditEntry { ActorUserId = actorId, Action = action, CentreId = centreId, Detail = detail, At = clock.GetUtcNow() });

    private async Task<AppUser> FindOrCreateUserAsync(string email, string name, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new AppUser { Email = email, Name = name };
            db.Users.Add(user);
        }
        return user;
    }

    private static PlatformResult? CheckOwner(string? rawName, string? rawEmail, out string name, out string email)
    {
        name = (rawName ?? "").Trim();
        email = (rawEmail ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0 || name.Length > MaxName) return Invalid("The owner's name is required.");
        if (email.Length > 200 || !email.Contains('@')) return Invalid("Enter a valid owner email.");
        return null;
    }

    private static PlatformResult Invalid(string message) => new(PlatformOutcome.Invalid, message);
    private static PlatformResult Conflict(string message) => new(PlatformOutcome.Conflict, message);
}
