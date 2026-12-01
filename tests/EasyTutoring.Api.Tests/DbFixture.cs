using EasyTutoring.Api.Auth;
using EasyTutoring.Api.Services;
using Microsoft.Extensions.Configuration;
using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Tenancy;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace EasyTutoring.Api.Tests;

public sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Swallows sign-in emails so tests never try to reach a mail server.</summary>
public sealed class NullEmailSender : IEmailSender
{
    public Task SendAsync(string to, string subject, string textBody, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>
/// Real Postgres in a container (Podman or Docker) with the production role split:
/// migrations/seed run as easytutoring_owner, the code under test connects as easytutoring_app (RLS enforced).
/// If Docker is not available the fixture marks itself unavailable and tests are skipped (not passed).
/// </summary>
public sealed class DbFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    public bool Available { get; private set; }
    public string? UnavailableReason { get; private set; }
    public string OwnerCs { get; private set; } = "";
    public string AppCs { get; private set; } = "";
    public FakeClock Clock { get; } = new();
    public Guid TenantA { get; private set; }   // sunrise-tutoring
    public Guid TenantB { get; private set; }   // bright-minds

    // Local dev default: the Postgres you already run (e.g. a Podman container on 5432) after scripts/setup created
    // the easytutoring_owner role. The owner role has CREATEDB, so no superuser is needed.
    private const string DefaultLocalOwner =
        "Host=localhost;Port=5432;Database=postgres;Username=easytutoring_owner;Password=easytutoring_owner_dev;Timeout=3";

    private string? _tempDatabase;
    private string? _maintenanceCs;

    public async Task InitializeAsync()
    {
        // 1) EASYTUTORING_TEST_OWNER_CONNECTION if set; else 2) Testcontainers (Docker/Podman); else 3) local Postgres.
        var explicitCs = Environment.GetEnvironmentVariable("EASYTUTORING_TEST_OWNER_CONNECTION");
        var ok = explicitCs is not null
            ? await TryExternalAsync(explicitCs)
            : await TryContainerAsync() || await TryExternalAsync(DefaultLocalOwner);
        if (!ok) return;

        var owner = new ServiceCollection().AddEasyTutoringData(OwnerCs, withTenantInterceptor: false).BuildServiceProvider();
        await using (var scope = owner.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            await Seeder.SeedAsync(db);
            TenantA = (await db.Tenants.SingleAsync(t => t.Slug == "sunrise-tutoring")).Id;
            TenantB = (await db.Tenants.SingleAsync(t => t.Slug == "bright-minds")).Id;
        }
        Available = true;
    }

    private async Task<bool> TryContainerAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder("docker.io/library/postgres:17.6-alpine")
                .WithDatabase("easytutoring").WithUsername("easytutoring_owner").WithPassword("owner_pw").Build();
            await _container.StartAsync();
            OwnerCs = _container.GetConnectionString();
            AppCs = new NpgsqlConnectionStringBuilder(OwnerCs) { Username = "easytutoring_app", Password = "easytutoring_app_dev" }.ConnectionString;
            await using var conn = new NpgsqlConnection(OwnerCs);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "init.sql")), conn);
            await cmd.ExecuteNonQueryAsync();
            return true;
        }
        catch (Exception ex)
        {
            UnavailableReason = "Container runtime unavailable (" + ex.GetType().Name + ") and no local Postgres reachable";
            return false;
        }
    }

    /// <summary>Uses an existing server: creates a throwaway database owned by easytutoring_owner and drops it afterwards.</summary>
    private async Task<bool> TryExternalAsync(string ownerConnection)
    {
        try
        {
            var name = "easytutoring_test_" + Guid.NewGuid().ToString("N")[..8];
            _maintenanceCs = new NpgsqlConnectionStringBuilder(ownerConnection) { Database = "postgres" }.ConnectionString;
            await using (var admin = new NpgsqlConnection(_maintenanceCs))
            {
                await admin.OpenAsync();
                await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
                await create.ExecuteNonQueryAsync();
            }
            _tempDatabase = name;
            OwnerCs = new NpgsqlConnectionStringBuilder(ownerConnection) { Database = name }.ConnectionString;
            AppCs = new NpgsqlConnectionStringBuilder(OwnerCs) { Username = "easytutoring_app", Password = "easytutoring_app_dev" }.ConnectionString;

            await using var conn = new NpgsqlConnection(OwnerCs);
            await conn.OpenAsync();
            await using var grants = new NpgsqlCommand(
                $"GRANT CONNECT ON DATABASE \"{name}\" TO easytutoring_app; GRANT USAGE ON SCHEMA public TO easytutoring_app;", conn);
            await grants.ExecuteNonQueryAsync();
            return true;
        }
        catch (Exception ex)
        {
            UnavailableReason = "No Postgres available for tests (" + ex.GetType().Name + "). Start your local Postgres and run scripts/setup, "
                              + "or set EASYTUTORING_TEST_OWNER_CONNECTION, or start a Docker/Podman API for Testcontainers.";
            return false;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null) await _container.DisposeAsync();
        if (_tempDatabase is not null && _maintenanceCs is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(_maintenanceCs);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_tempDatabase}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    public void RequireDocker() => Skip.IfNot(Available, UnavailableReason ?? "Docker unavailable");

    private ServiceProvider BuildApp()
    {
        var services = new ServiceCollection();
        services.AddEasyTutoringData(AppCs);                       // restricted role + RLS interceptor
        services.AddSingleton<TimeProvider>(Clock);
        services.AddScoped<EnrolmentService>();
        services.AddScoped<ClassService>();
        services.AddScoped<FeeService>();
        services.AddScoped<TeachingAccess>();
        services.AddScoped<IFileStore, DbFileStore>();
        services.AddScoped<TeachingService>();
        services.AddScoped<CurriculumService>();
        services.AddScoped<ClassroomService>();
        services.AddScoped<VenueService>();
        services.AddScoped<SubjectService>();
        services.AddScoped<AssessmentService>();
        services.AddScoped<ReportService>();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IEmailSender, NullEmailSender>();
        services.AddScoped<MagicLinkService>();
        services.AddScoped<PlatformService>();
        return services.BuildServiceProvider();
    }

    /// <summary>A DI scope with no tenant at all (what the platform area runs as): RLS then shows tenant tables as empty.</summary>
    public AsyncServiceScope NoTenantScope()
    {
        _app ??= BuildApp();
        return _app.CreateAsyncScope();
    }

    private ServiceProvider? _app;

    /// <summary>A DI scope acting as a member of the given tenant, connected as the restricted app role.</summary>
    public AsyncServiceScope Scope(Guid tenantId, Guid? userId = null, Role role = Role.Owner)
    {
        _app ??= BuildApp();
        var scope = _app.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<TenantContext>();
        ctx.TenantId = tenantId; ctx.UserId = userId; ctx.Role = role;
        return scope;
    }

    /// <summary>The id of a subject in a centre's list, created if missing (tests build classes straight in the database).</summary>
    public async Task<Guid> SubjectIdAsync(Guid tenantId, string name = "Test")
    {
        await using var owner = OwnerDb();
        var existing = await owner.Subjects.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Name == name);
        if (existing is not null) return existing.Id;
        var created = new Subject { TenantId = tenantId, Name = name };
        owner.Subjects.Add(created);
        await owner.SaveChangesAsync();
        return created.Id;
    }

    /// <summary>Owner-role context for arranging/inspecting data across tenants.</summary>
    public AppDbContext OwnerDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(OwnerCs).UseSnakeCaseNamingConvention().Options;
        return new AppDbContext(options, new TenantContext());
    }
}

[CollectionDefinition("db")]
public class DbCollection : ICollectionFixture<DbFixture>;
