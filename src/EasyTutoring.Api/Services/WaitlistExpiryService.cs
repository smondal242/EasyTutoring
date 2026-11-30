using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;

namespace EasyTutoring.Api.Services;

/// <summary>
/// Periodically expires stale waitlist offers for every tenant and passes the seat to the next family.
/// Safe with several API replicas: each action locks the class row and re-checks state inside a transaction.
/// Swap for Hangfire/Quartz when more scheduled work appears.
/// </summary>
public sealed class WaitlistExpiryService(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<WaitlistExpiryService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = config.GetValue("Waitlist:ExpiryCheckSeconds", 60);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { log.LogError(ex, "Waitlist expiry run failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        List<Core.Entities.Tenant> tenants;
        await using (var scope = scopes.CreateAsyncScope())
            tenants = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Tenants.AsNoTracking().ToListAsync(ct);

        foreach (var t in tenants)
        {
            await using var scope = scopes.CreateAsyncScope();
            var ctx = scope.ServiceProvider.GetRequiredService<TenantContext>();
            ctx.TenantId = t.Id;
            ctx.TimeZoneId = t.TimeZoneId;
            var expired = await scope.ServiceProvider.GetRequiredService<EnrolmentService>().ExpireOffersAsync(ct);
            if (expired > 0) log.LogInformation("Tenant {Slug}: expired {Count} waitlist offers", t.Slug, expired);
        }
    }
}
