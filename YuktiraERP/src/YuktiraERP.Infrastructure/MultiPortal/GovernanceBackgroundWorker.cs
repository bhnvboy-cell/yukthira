using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.MultiPortal;

/// <summary>
/// Periodic governance worker:
/// 1. Escalates overdue MSMP GRC approvals past their SLA.
/// 2. De-provisions expired temporary role assignments (Mover grace periods / time-boxed access).
/// 3. Auto-revokes unreviewed assignments on overdue UAR campaigns.
/// </summary>
public class GovernanceBackgroundWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<GovernanceBackgroundWorker> _logger;

    public GovernanceBackgroundWorker(IServiceScopeFactory scopes, ILogger<GovernanceBackgroundWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<YuktiraDbContext>();
                var grc = scope.ServiceProvider.GetRequiredService<IGrcGovernanceService>();
                var ips = scope.ServiceProvider.GetRequiredService<IIdentityProvisioningService>();

                var tenantIds = await db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(stoppingToken);
                foreach (var tid in tenantIds)
                {
                    await grc.EscalateOverdueApprovalsAsync(tid, stoppingToken);
                    await ips.ExpireTemporaryRolesAsync(tid, stoppingToken);
                    await grc.ExpireOverdueUarCampaignsAsync(tid, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "GovernanceBackgroundWorker cycle encountered an error.");
            }
        }
    }
}
