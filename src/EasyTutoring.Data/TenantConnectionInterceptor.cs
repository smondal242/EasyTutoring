using System.Data.Common;
using EasyTutoring.Core.Tenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EasyTutoring.Data;

/// <summary>
/// Sets the Postgres session variable app.tenant_id every time a connection is opened,
/// so Row-Level Security policies see the current tenant. An empty value matches no rows.
/// </summary>
public sealed class TenantConnectionInterceptor(TenantContext tenant) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var cmd = Build(connection);
        cmd.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = Build(connection);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand Build(DbConnection connection)
    {
        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, false)";
        var p = cmd.CreateParameter();
        p.ParameterName = "t";
        p.Value = tenant.TenantId?.ToString() ?? "";
        cmd.Parameters.Add(p);
        return cmd;
    }
}
