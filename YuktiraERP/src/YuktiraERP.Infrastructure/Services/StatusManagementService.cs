using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class StatusManagementService : IStatusManagementService
{
    private readonly YuktiraDbContext _db;

    public StatusManagementService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<StatusTransitionResult> TryTransitionAsync(Guid tenantId, string objectType, string objectId,
        string fromStatus, string toStatus, string actionCode, string actor, string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(objectType) || string.IsNullOrWhiteSpace(objectId))
            return new StatusTransitionResult(false, false, "Object type and object id are required.");

        // Idempotent replay: the latest log row for this object already holds the target status.
        var latest = await _db.DocumentStatusLogs.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.ObjectType == objectType && l.ObjectId == objectId)
            .OrderByDescending(l => l.OccurredAtUtc).ThenByDescending(l => l.CreatedAt)
            .FirstOrDefaultAsync();
        if (latest != null && latest.ToStatus == toStatus)
            return new StatusTransitionResult(true, true, $"Status {toStatus} already applied.");

        var currentStatus = latest?.ToStatus ?? fromStatus;

        var rule = await _db.StatusTransitionRules.AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.TenantId == tenantId &&
                r.ObjectType == objectType &&
                r.FromStatus == currentStatus &&
                r.ToStatus == toStatus &&
                r.IsActive);
        if (rule == null)
            return new StatusTransitionResult(false, false,
                $"Transition {objectType} {currentStatus} -> {toStatus} is not allowed.");

        _db.DocumentStatusLogs.Add(new DocumentStatusLogEntity
        {
            TenantId = tenantId,
            ObjectType = objectType,
            ObjectId = objectId,
            FromStatus = currentStatus,
            ToStatus = toStatus,
            ActionCode = actionCode,
            Actor = actor,
            OccurredAtUtc = DateTime.UtcNow,
            Reason = reason ?? ""
        });
        await _db.SaveChangesAsync();
        return new StatusTransitionResult(true, false, $"Status changed {currentStatus} -> {toStatus}.");
    }

    public async Task<List<string>> GetAllowedTransitionsAsync(Guid tenantId, string objectType, string fromStatus)
    {
        return await _db.StatusTransitionRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ObjectType == objectType && r.FromStatus == fromStatus && r.IsActive)
            .OrderBy(r => r.ToStatus)
            .Select(r => r.ToStatus)
            .ToListAsync();
    }

    public async Task<List<StatusLogEntry>> GetHistoryAsync(Guid tenantId, string objectType, string objectId)
    {
        return await _db.DocumentStatusLogs.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.ObjectType == objectType && l.ObjectId == objectId)
            .OrderBy(l => l.OccurredAtUtc).ThenBy(l => l.CreatedAt)
            .Select(l => new StatusLogEntry(l.ObjectType, l.ObjectId, l.FromStatus, l.ToStatus,
                l.ActionCode, l.Actor, l.OccurredAtUtc, l.Reason))
            .ToListAsync();
    }

    public async Task SeedDefaultsAsync(Guid tenantId)
    {
        if (await _db.StatusTransitionRules.AnyAsync(r => r.TenantId == tenantId))
            return;

        var rules = new List<StatusTransitionRuleEntity>();
        void Add(string objectType, string from, string to, string action)
            => rules.Add(new StatusTransitionRuleEntity
            {
                TenantId = tenantId,
                ObjectType = objectType,
                FromStatus = from,
                ToStatus = to,
                ActionCode = action
            });

        // Purchase order
        Add("PurchaseOrder", "DRAFT", "PENDING_APPROVAL", "SUBMIT");
        Add("PurchaseOrder", "PENDING_APPROVAL", "APPROVED", "APPROVE");
        Add("PurchaseOrder", "PENDING_APPROVAL", "REJECTED", "REJECT");
        Add("PurchaseOrder", "APPROVED", "SENT", "SEND");
        Add("PurchaseOrder", "SENT", "PARTIALLY_RECEIVED", "GR");
        Add("PurchaseOrder", "PARTIALLY_RECEIVED", "RECEIVED", "GR");
        Add("PurchaseOrder", "RECEIVED", "CLOSED", "CLOSE");
        // Inspection lot
        Add("InspectionLot", "CREATED", "IN_INSPECTION", "START");
        Add("InspectionLot", "IN_INSPECTION", "RESULTS_RECORDED", "RECORD_RESULTS");
        Add("InspectionLot", "RESULTS_RECORDED", "UD_POSTED", "USAGE_DECISION");
        Add("InspectionLot", "UD_POSTED", "CLOSED", "CLOSE");
        // Sales order
        Add("SalesOrder", "DRAFT", "CONFIRMED", "CONFIRM");
        Add("SalesOrder", "CONFIRMED", "DELIVERED", "DELIVER");
        Add("SalesOrder", "DELIVERED", "BILLED", "BILL");
        Add("SalesOrder", "BILLED", "COMPLETED", "COMPLETE");
        // Journal entry
        Add("JournalEntry", "DRAFT", "POSTED", "POST");
        Add("JournalEntry", "POSTED", "REVERSED", "REVERSE");

        _db.StatusTransitionRules.AddRange(rules);
        await _db.SaveChangesAsync();
    }
}
