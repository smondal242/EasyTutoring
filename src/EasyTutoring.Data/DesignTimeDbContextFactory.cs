using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EasyTutoring.Data;

/// <summary>Used only by `dotnet ef` tooling. Override with EASYTUTORING_OWNER_CONNECTION.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("EASYTUTORING_OWNER_CONNECTION")
                 ?? "Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_owner;Password=easytutoring_owner_dev";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        return new AppDbContext(options, new TenantContext());
    }
}
