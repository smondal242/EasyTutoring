using EasyTutoring.Api.Services;
using EasyTutoring.Core.Entities;
using EasyTutoring.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EasyTutoring.Api.Tests;

/// <summary>The most important tests in the project: tenant A must never see or change tenant B's data.</summary>
[Collection("db")]
public class TenantIsolationTests(DbFixture fx)
{
    private async Task<long> RawCount(string table, Guid? tenantSetting)
    {
        // Connect as the restricted app role directly, bypassing EF filters, to prove RLS alone isolates.
        await using var conn = new NpgsqlConnection(fx.AppCs);
        await conn.OpenAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenantSetting?.ToString() ?? "");
            await set.ExecuteNonQueryAsync();
        }
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {table}", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [SkippableFact]
    public async Task Rls_fails_closed_when_no_tenant_is_set()
    {
        fx.RequireDocker();
        foreach (var table in DbContextTables())
            Assert.Equal(0, await RawCount(table, null));
    }

    [SkippableFact]
    public async Task Rls_returns_only_the_current_tenants_rows()
    {
        fx.RequireDocker();
        await using var owner = fx.OwnerDb();
        var expectedA = await owner.Teachers.IgnoreQueryFilters().CountAsync(t => t.TenantId == fx.TenantA);
        var total = await owner.Teachers.IgnoreQueryFilters().CountAsync();

        Assert.True(expectedA > 0 && total > expectedA, "seed should contain teachers for both tenants");
        Assert.Equal(expectedA, await RawCount("teachers", fx.TenantA));
    }

    [SkippableFact]
    public async Task Rls_blocks_inserting_rows_for_another_tenant()
    {
        fx.RequireDocker();
        await using var conn = new NpgsqlConnection(fx.AppCs);
        await conn.OpenAsync();
        await using (var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", fx.TenantA.ToString());
            await set.ExecuteNonQueryAsync();
        }
        await using var insert = new NpgsqlCommand(
            "INSERT INTO teachers (id, tenant_id, name) VALUES (gen_random_uuid(), @other, 'Intruder')", conn);
        insert.Parameters.AddWithValue("other", fx.TenantB);
        await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
    }

    [SkippableFact]
    public async Task Ef_context_only_sees_its_own_tenant()
    {
        fx.RequireDocker();
        await using var scope = fx.Scope(fx.TenantA);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.All(await db.Teachers.ToListAsync(), t => Assert.Equal(fx.TenantA, t.TenantId));
        Assert.All(await db.Students.ToListAsync(), s => Assert.Equal(fx.TenantA, s.TenantId));
    }

    [SkippableFact]
    public async Task Cannot_enrol_a_student_from_another_tenant()
    {
        fx.RequireDocker();
        await using var owner = fx.OwnerDb();
        var seriesA = await owner.ClassSeries.IgnoreQueryFilters().FirstAsync(c => c.TenantId == fx.TenantA);
        var studentB = await owner.Students.IgnoreQueryFilters().FirstAsync(s => s.TenantId == fx.TenantB);

        await using var scope = fx.Scope(fx.TenantA);
        var result = await scope.ServiceProvider.GetRequiredService<EnrolmentService>()
            .EnrolAsync(seriesA.Id, studentB.Id, CancellationToken.None);
        Assert.Equal(Outcome.NotFound, result.Outcome);
    }

    [SkippableFact]
    public async Task Savechanges_refuses_cross_tenant_writes()
    {
        fx.RequireDocker();
        await using var scope = fx.Scope(fx.TenantA);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Teachers.Add(new Teacher { TenantId = fx.TenantB, Name = "Intruder" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [SkippableFact]
    public async Task Every_table_with_a_tenant_id_column_has_row_level_security()
    {
        fx.RequireDocker();
        await using var conn = new NpgsqlConnection(fx.OwnerCs);
        await conn.OpenAsync();
        // memberships is intentionally global: it is how a user's tenants are discovered at sign-in.
        const string sql = @"
            SELECT c.relname FROM pg_class c
            JOIN information_schema.columns col ON col.table_name = c.relname AND col.table_schema = 'public'
            WHERE col.column_name = 'tenant_id' AND c.relkind = 'r' AND NOT c.relrowsecurity
              AND c.relname <> 'memberships'";
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var missing = new List<string>();
        while (await reader.ReadAsync()) missing.Add(reader.GetString(0));
        Assert.True(missing.Count == 0, "Tables with tenant_id but no RLS: " + string.Join(", ", missing));
    }

    private static IEnumerable<string> DbContextTables() => AppDbContext.TenantTables;
}
