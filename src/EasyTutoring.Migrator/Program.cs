using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// Applies EF migrations (and optionally dev seed data) using the OWNER connection.
// Runs as: local command, docker-compose one-shot, or a Kubernetes/Container Apps init job.
//   dotnet run --project src/EasyTutoring.Migrator -- [--seed]
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var cs = config["EASYTUTORING_OWNER_CONNECTION"] ?? config["ConnectionStrings:Owner"]
         ?? "Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_owner;Password=easytutoring_owner_dev";

var services = new ServiceCollection().AddEasyTutoringData(cs, withTenantInterceptor: false).BuildServiceProvider();
await using var scope = services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

// Postgres may still be starting (docker compose); retry briefly.
for (var attempt = 1; ; attempt++)
{
    try { await db.Database.MigrateAsync(); break; }
    catch (Exception ex) when (attempt < 15)
    {
        Console.WriteLine($"Database not ready ({ex.GetType().Name}); retry {attempt}/15...");
        await Task.Delay(2000);
    }
}
Console.WriteLine("Migrations applied.");

if (args.Contains("--seed"))
{
    await Seeder.SeedAsync(db);
    Console.WriteLine("Seed data ensured.");
}
