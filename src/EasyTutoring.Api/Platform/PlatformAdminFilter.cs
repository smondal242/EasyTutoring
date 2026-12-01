using System.Security.Claims;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Platform;

/// <summary>
/// Guards every /api/platform call: the caller must be in platform_admins (checked on each request, so removing
/// someone takes effect at once) AND must have signed in within the last 8 hours. The sign-in time is stamped into the
/// cookie by /auth/verify. A 30-day cookie is fine for a parent, but this account can create centre owners, so it
/// has to re-prove access to its mailbox every day.
/// A platform admin holds no centre membership, so they cannot reach any /api/centre/{slug} data either.
/// </summary>
public sealed class PlatformAdminFilter(TimeProvider clock) : IEndpointFilter
{
    public static readonly TimeSpan MaxSignInAge = TimeSpan.FromHours(8);
    public const string AuthTimeClaim = "auth_time";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();

        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        if (!await db.PlatformAdmins.AsNoTracking().AnyAsync(a => a.UserId == userId))
            return Results.Json(new { code = "forbidden", message = "This area is for platform administrators." }, statusCode: 403);

        var signedInAt = long.TryParse(http.User.FindFirstValue(AuthTimeClaim), out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds) : (DateTimeOffset?)null;
        if (signedInAt is null || clock.GetUtcNow() - signedInAt > MaxSignInAge)
            return Results.Json(new { code = "reauth", message = "Please sign in again to use the platform area." }, statusCode: 401);

        return await next(ctx);
    }
}
