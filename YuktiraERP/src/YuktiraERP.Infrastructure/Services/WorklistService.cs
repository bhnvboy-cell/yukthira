using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class WorklistService : IWorklistService
{
    private readonly YuktiraDbContext _db;

    public WorklistService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<WorklistSummary> GetWorklistAsync(Guid tenantId, DateTime? asOfUtc = null,
        CancellationToken ct = default)
    {
        var asOf = asOfUtc ?? DateTime.UtcNow;
        var items = new List<WorklistItem>();

        var pendingApprovals = await _db.ApprovalRequests.CountAsync(a =>
            a.TenantId == tenantId && a.Status == "Pending", ct);
        if (pendingApprovals > 0)
            items.Add(new("Approvals", "Pending approval requests", "/Approval/Pending", "High", pendingApprovals));

        var openExceptions = await _db.ExceptionWorklistItems.CountAsync(i =>
            i.TenantId == tenantId && (i.Status == "Open" || i.Status == "InProgress"), ct);
        if (openExceptions > 0)
            items.Add(new("Exceptions", "Open exception worklist items", "/Admin/Exceptions", "High", openExceptions));

        var failedAutomation = await _db.AutomationLogs.CountAsync(l =>
            l.TenantId == tenantId && l.Status == "Failed", ct);
        if (failedAutomation > 0)
            items.Add(new("Automation", "Failed automatic steps", "/Admin/AutomationLog", "Medium", failedAutomation));

        var nearExhaustedRanges = await _db.NumberRangeDefinitions.CountAsync(n =>
            n.TenantId == tenantId && n.MaxNumber != null &&
            n.NextNumber * 100m / n.MaxNumber.Value >= (n.WarningThresholdPercent ?? 80), ct);
        if (nearExhaustedRanges > 0)
            items.Add(new("Number ranges", "Number ranges near exhaustion", "/Admin/NumberRanges", "Medium", nearExhaustedRanges));

        var overdueLots = await _db.InspectionLots.CountAsync(l =>
            l.TenantId == tenantId && l.Status == "InInspection" &&
            l.StartDate != null && l.StartDate < asOf.AddDays(-7), ct);
        if (overdueLots > 0)
            items.Add(new("Quality", "Inspection lots overdue (> 7 days)", "/QM/InspectionLot/Select", "High", overdueLots));

        var openPurchaseOrders = await _db.PurchaseOrders.CountAsync(p =>
            p.TenantId == tenantId && p.Status == "Pending", ct);
        if (openPurchaseOrders > 0)
            items.Add(new("Purchasing", "Purchase orders awaiting release", "/MM/PO/Create", "Low", openPurchaseOrders));

        return new WorklistSummary(items, asOf);
    }
}
