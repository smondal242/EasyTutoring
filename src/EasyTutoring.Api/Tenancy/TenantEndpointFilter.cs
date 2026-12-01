using System.Security.Claims;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Tenancy;

/// <summary>
/// For every /api/centre/{slug}/... call: resolve the tenant from the URL, require the signed-in user to hold a
/// membership there, then populate <see cref="TenantContext"/> (which drives EF filters and Postgres RLS).
/// Unknown tenant and "not a member" both return 404 so tenants cannot be probed.
/// </summary>
public sealed class TenantEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        var userIdText = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdText, out var userId)) return Results.Unauthorized();

        var slug = http.Request.RouteValues["slug"] as string;
        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Slug == slug);
        if (tenant is null) return Results.NotFound();

        var membership = await db.Memberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.TenantId == tenant.Id && m.UserId == userId);
        if (membership is null) return Results.NotFound();

        var tc = http.RequestServices.GetRequiredService<TenantContext>();
        tc.TenantId = tenant.Id;
        tc.UserId = userId;
        tc.Role = membership.Role;
        tc.TimeZoneId = tenant.TimeZoneId;
        return await next(ctx);
    }
}
