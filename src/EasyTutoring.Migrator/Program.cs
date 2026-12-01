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

// Bootstrap the first platform operator (the person who runs EasyTutoring, not a centre owner). Safe to re-run.
//   dotnet run --project src/EasyTutoring.Migrator -- --add-platform-admin you@example.com [--name "Your Name"]
var adminAt = Array.IndexOf(args, "--add-platform-admin");
if (adminAt >= 0)
{
    var email = (adminAt + 1 < args.Length ? args[adminAt + 1] : "").Trim().ToLowerInvariant();
    if (!email.Contains('@') || email.StartsWith("--"))
    {
        Console.Error.WriteLine("Usage: --add-platform-admin <email> [--name \"Display Name\"]");
        return 1;
    }
    var nameAt = Array.IndexOf(args, "--name");
    var name = nameAt >= 0 && nameAt + 1 < args.Length ? args[nameAt + 1] : email.Split('@')[0];

    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    if (user is null) { user = new EasyTutoring.Core.Entities.AppUser { Email = email, Name = name }; db.Users.Add(user); }
    var already = await db.PlatformAdmins.AnyAsync(a => a.UserId == user.Id);
    if (!already) db.PlatformAdmins.Add(new EasyTutoring.Core.Entities.PlatformAdmin { UserId = user.Id });
    await db.SaveChangesAsync();
    Console.WriteLine(already ? $"{email} is already a platform admin." : $"{email} is now a platform admin. Sign in at /login, then open /platform.");
}
return 0;
