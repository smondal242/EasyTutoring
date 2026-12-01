using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EasyTutoring.Core.Entities;
using EasyTutoring.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Auth;

/// <summary>Passwordless sign-in: a single-use, short-lived link is emailed; opening it sets a cookie.</summary>
public sealed class MagicLinkService(AppDbContext db, IEmailSender email, IConfiguration config, TimeProvider clock,
    ILogger<MagicLinkService> log)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(20);

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Returns the link (for dev convenience) or null if the email is unknown.</summary>
    public async Task<string?> SendAsync(string emailAddress, HttpRequest request, CancellationToken ct)
    {
        var normalised = emailAddress.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalised, ct);
        if (user is null) return null;

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        db.LoginTokens.Add(new LoginToken { UserId = user.Id, TokenHash = Hash(token), ExpiresAt = clock.GetUtcNow() + Lifetime });
        await db.SaveChangesAsync(ct);

        var baseUrl = (config["App:PublicBaseUrl"] ?? $"{request.Scheme}://{request.Host}").TrimEnd('/');
        var link = $"{baseUrl}/api/auth/verify?token={token}";
        // Send in the background so the response is instant even when the mail server is slow or down, and so
        // response time does not reveal whether the account exists. Failures are logged, never surfaced.
        var (to, name) = (user.Email, user.Name);
        _ = Task.Run(async () =>
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await email.SendAsync(to, "Your sign-in link",
                    $"Hi {name},\n\nUse this link to sign in (valid for {Lifetime.TotalMinutes:0} minutes, one use):\n{link}\n\n" +
                    "If you did not request this, you can ignore this email.", timeout.Token);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Could not send sign-in email to {Email}. Is the mail server (Mailpit/SMTP) running?", to);
            }
        });
        return link;
    }
}

public static class AuthEndpoints
{
    public static void Map(RouteGroupBuilder api, IHostEnvironment env)
    {
        var auth = api.MapGroup("/auth").RequireRateLimiting("auth");

        auth.MapPost("/request-link", async (RequestLinkDto dto, MagicLinkService svc, HttpRequest req, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains('@'))
                return Results.BadRequest(new { code = "invalid_email", message = "Enter a valid email address." });
            var link = await svc.SendAsync(dto.Email, req, ct);
            // Same response whether or not the email exists (no account enumeration).
            return Results.Ok(new { ok = true, devLink = env.IsDevelopment() ? link : null });
        });

        auth.MapGet("/verify", async (string token, AppDbContext db, HttpContext http, TimeProvider clock) =>
        {
            var hash = MagicLinkService.Hash(token);
            var now = clock.GetUtcNow();
            var row = await db.LoginTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
            if (row is null || row.UsedAt is not null || row.ExpiresAt <= now)
                return Results.Redirect("/login?error=expired");

            row.UsedAt = now;
            var user = await db.Users.FirstAsync(u => u.Id == row.UserId);
            await db.SaveChangesAsync();

            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Name),
                 new Claim(ClaimTypes.Email, user.Email),
                 // When this person actually proved access to their mailbox; the platform area requires it to be recent.
                 new Claim(Platform.PlatformAdminFilter.AuthTimeClaim, now.ToUnixTimeSeconds().ToString())],
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = true });
            return Results.Redirect("/");
        });

        api.MapPost("/auth/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        api.MapGet("/me", async (ClaimsPrincipal principal, AppDbContext db) =>
        {
            var id = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (user is null) return Results.Unauthorized();
            var tenants = await (from m in db.Memberships.AsNoTracking()
                                 join t in db.Tenants.AsNoTracking() on m.TenantId equals t.Id
                                 where m.UserId == id
                                 select new { t.Slug, t.Name, Role = m.Role.ToString() }).ToListAsync();
            var isPlatformAdmin = await db.PlatformAdmins.AsNoTracking().AnyAsync(a => a.UserId == id);
            return Results.Ok(new { user.Id, user.Name, user.Email, tenants, isPlatformAdmin });
        }).RequireAuthorization();
    }
}
