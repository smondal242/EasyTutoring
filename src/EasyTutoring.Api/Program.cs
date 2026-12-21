using System.Threading.RateLimiting;
using EasyTutoring.Api.Auth;
using EasyTutoring.Api.Endpoints;
using EasyTutoring.Api.Services;
using EasyTutoring.Api.Tenancy;
using EasyTutoring.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The API connects as the restricted role (NOT the table owner), so Postgres RLS is enforced.
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_app;Password=easytutoring_app_dev";
builder.Services.AddEasyTutoringData(connectionString);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "easytutoring.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();

// Requests per minute. Defaults are the production values; tests and load tests raise them through configuration
// (RateLimiting__AuthPerMinute / RateLimiting__PlatformPerMinute) because every in-process client shares one "IP".
var authPerMinute = builder.Configuration.GetValue("RateLimiting:AuthPerMinute", 10);
var platformPerMinute = builder.Configuration.GetValue("RateLimiting:PlatformPerMinute", 30);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1) }));
    // Platform area: few legitimate users, and each call can email a sign-in link, so keep it tight.
    o.AddPolicy("platform", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.Identity?.Name ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = platformPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

// Behind Azure Container Apps / AWS load balancers TLS is terminated upstream.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

builder.Services.AddScoped<MagicLinkService>();
builder.Services.AddScoped<EnrolmentService>();
builder.Services.AddScoped<ClassService>();
builder.Services.AddScoped<FeeService>();
builder.Services.AddScoped<TeachingAccess>();
builder.Services.AddScoped<IFileStore, DbFileStore>();
builder.Services.AddScoped<TeachingService>();
builder.Services.AddScoped<CurriculumService>();
builder.Services.AddScoped<ClassroomService>();
builder.Services.AddScoped<VenueService>();
builder.Services.AddScoped<SubjectService>();
builder.Services.AddScoped<AssessmentService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<PlatformService>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["Smtp:Host"]))
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
else
    builder.Services.AddSingleton<IEmailSender, LogEmailSender>();
if (builder.Configuration.GetValue("Waitlist:ExpiryJobEnabled", true))
    builder.Services.AddHostedService<WaitlistExpiryService>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// CSRF defence for cookie auth: state-changing API calls must carry a custom header, which browsers
// only allow same-origin (cross-site forms/fetches cannot add it without a CORS preflight we never grant).
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api")
        && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && !HttpMethods.IsOptions(ctx.Request.Method)
        && ctx.Request.Headers["X-Requested-With"] != "easytutoring-web")
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsJsonAsync(new { code = "csrf", message = "Missing required header." });
        return;
    }
    await next();
});

if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.MapGet("/health", async (AppDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));

var api = app.MapGroup("/api");
AuthEndpoints.Map(api, app.Environment);
var tenant = api.MapGroup("/centre/{slug}").RequireAuthorization().AddEndpointFilter<TenantEndpointFilter>();
TenantEndpoints.Map(tenant);
TeachingEndpoints.Map(tenant);
PlatformEndpoints.Map(api, app.Environment);   // /api/platform: its own group, never goes through the tenant filter
api.Map("/{**rest}", () => Results.NotFound());

// Production: the built SPA (web/dist) is copied to wwwroot, so API and UI share one origin and one container.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;   // for WebApplicationFactory in tests
