using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Data;

/// <summary>
/// Opt-in (Database:RlsEnabled=true) defence-in-depth. Pushes the authenticated tenant into the
/// PostgreSQL session so the `tenant_isolation_*` row-level-security policies added by migration 072
/// become authoritative. When no tenant is resolved the context is cleared, keeping background jobs
/// and migrations permissive.
/// </summary>
public sealed class TenantRlsInterceptor : DbConnectionInterceptor
{
    private readonly ITenantContext _tenantContext;

    public TenantRlsInterceptor(ITenantContext tenantContext) => _tenantContext = tenantContext;

    private string TenantValue()
    {
        var id = _tenantContext.TenantId;
        return id == Guid.Empty ? string.Empty : id.ToString();
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        => SetContext(connection, TenantValue());

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
        => await SetContextAsync(connection, TenantValue(), cancellationToken);

    public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
        => SetContext(connection, string.Empty);

    public override async Task ConnectionClosedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData)
        => await SetContextAsync(connection, string.Empty, CancellationToken.None);

    private static void SetContext(DbConnection connection, string tenant)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
            var p = command.CreateParameter();
            p.ParameterName = "tenant";
            p.Value = tenant;
            command.Parameters.Add(p);
            command.ExecuteNonQuery();
        }
        catch
        {
            // RLS context is best-effort; never break the request because of telemetry of tenant setting.
        }
    }

    private static async Task SetContextAsync(DbConnection connection, string tenant, CancellationToken ct)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
            var p = command.CreateParameter();
            p.ParameterName = "tenant";
            p.Value = tenant;
            command.Parameters.Add(p);
            await command.ExecuteNonQueryAsync(ct);
        }
        catch
        {
            // Best-effort; see SetContext.
        }
    }
}
