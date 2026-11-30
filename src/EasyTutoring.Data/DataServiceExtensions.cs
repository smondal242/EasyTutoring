using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EasyTutoring.Data;

public static class DataServiceExtensions
{
    /// <param name="withTenantInterceptor">true for the API (runs as the restricted app role);
    /// false for the migrator/seeder (runs as table owner, bypasses RLS).</param>
    public static IServiceCollection AddEasyTutoringData(this IServiceCollection services, string connectionString,
        bool withTenantInterceptor = true)
    {
        services.AddScoped<TenantContext>();
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddDbContext<AppDbContext>((sp, o) =>
        {
            o.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
            if (withTenantInterceptor)
                o.AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>());
        });
        return services;
    }
}
