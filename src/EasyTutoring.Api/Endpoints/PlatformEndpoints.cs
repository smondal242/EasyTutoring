using System.Security.Claims;
using EasyTutoring.Api.Platform;
using EasyTutoring.Api.Services;

namespace EasyTutoring.Api.Endpoints;

/// <summary>
/// /api/platform: for the people who run EasyTutoring, not for centres. Creates centres and owners and shows counts.
/// Never touches tenant data (see <see cref="PlatformService"/>); guarded by <see cref="PlatformAdminFilter"/>.
/// </summary>
public static class PlatformEndpoints
{
    public static void Map(RouteGroupBuilder api, IHostEnvironment env)
    {
        var g = api.MapGroup("/platform").RequireAuthorization().RequireRateLimiting("platform")
            .AddEndpointFilter<PlatformAdminFilter>();

        g.MapGet("/centres", async (PlatformService svc, CancellationToken ct) => Results.Ok(await svc.ListCentresAsync(ct)));

        g.MapGet("/audit", async (PlatformService svc, CancellationToken ct, int? limit) =>
            Results.Ok(await svc.RecentAuditAsync(limit ?? 30, ct)));

        g.MapPost("/centres", async (CreateCentreDto dto, PlatformService svc, ClaimsPrincipal user, HttpRequest req, CancellationToken ct) =>
            ToHttp(await svc.CreateCentreAsync(dto, UserId(user), req, env.IsDevelopment(), ct), created: true));

        g.MapPost("/centres/{id:guid}/owners", async (Guid id, AddOwnerDto dto, PlatformService svc, ClaimsPrincipal user, HttpRequest req, CancellationToken ct) =>
            ToHttp(await svc.AddOwnerAsync(id, dto, UserId(user), req, env.IsDevelopment(), ct)));

        g.MapPost("/centres/{id:guid}/resend-owner-link", async (Guid id, PlatformService svc, ClaimsPrincipal user, HttpRequest req, CancellationToken ct) =>
            ToHttp(await svc.ResendOwnerLinkAsync(id, UserId(user), req, env.IsDevelopment(), ct)));
    }

    private static Guid UserId(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static IResult ToHttp(PlatformResult r, bool created = false) => r.Outcome switch
    {
        PlatformOutcome.Ok => created
            ? Results.Json(new { id = r.Id, message = r.Message, devLink = r.DevLink }, statusCode: 201)
            : Results.Ok(new { id = r.Id, message = r.Message, devLink = r.DevLink }),
        PlatformOutcome.NotFound => Results.Json(new { code = "not_found", message = r.Message }, statusCode: 404),
        PlatformOutcome.Conflict => Results.Json(new { code = "conflict", message = r.Message }, statusCode: 409),
        _ => Results.Json(new { code = "invalid", message = r.Message }, statusCode: 400),
    };
}
