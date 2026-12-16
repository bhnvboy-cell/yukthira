using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public sealed class DataRetentionService : IDataRetentionService
{
    private readonly YuktiraDbContext _db;

    public DataRetentionService(YuktiraDbContext db) => _db = db;

    public async Task<SubjectDsarExport> ExportSubjectDataAsync(Guid tenantId, string subjectId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(subjectId))
            throw new ArgumentException("SubjectId is required.", nameof(subjectId));

        var normalized = subjectId.Trim();

        var users = await _db.AdminUsers.AsNoTracking()
            .Where(u => u.Email == normalized || u.UserName == normalized || u.UserId == normalized)
            .Select(u => u.Id)
            .ToListAsync(ct);

        var employees = await _db.Employees.AsNoTracking()
            .CountAsync(e => e.TenantId == tenantId && (e.Email == normalized || e.Code == normalized || e.PersonnelNumber == normalized), ct);

        var customers = await _db.Customers.AsNoTracking()
            .CountAsync(c => c.TenantId == tenantId && (c.Code == normalized || c.Name == normalized || c.Phone == normalized), ct);

        var gdprRecords = await _db.GdprConsentAndRequests.AsNoTracking()
            .Where(g => g.TenantId == tenantId && g.SubjectId == normalized)
            .ToListAsync(ct);

        var auditMatches = users.Count == 0
            ? 0
            : await _db.AuditLogs.AsNoTracking()
                .CountAsync(a => a.TenantId == tenantId && a.UserId != null && users.Contains(a.UserId.Value), ct);

        var hasHold = gdprRecords.Any(g =>
            string.Equals(g.RecordType, "LEGAL_HOLD", StringComparison.OrdinalIgnoreCase)
            && g.IsGrantedOrHoldActive
            && !string.Equals(g.Status, "Released", StringComparison.OrdinalIgnoreCase));

        return new SubjectDsarExport(
            tenantId,
            normalized,
            DateTime.UtcNow,
            users.Count,
            employees,
            customers,
            gdprRecords.Count,
            auditMatches,
            hasHold);
    }

    public async Task<RetentionSweepResult> ExecuteRetentionSweepAsync(Guid tenantId, DateTime asOfUtc, string actor, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));

        var requests = await _db.GdprConsentAndRequests
            .Where(g => g.TenantId == tenantId
                        && g.RecordType == "ERASURE_REQUEST"
                        && (g.Status == "Pending" || g.Status == "Active"))
            .ToListAsync(ct);

        var activeHolds = await _db.GdprConsentAndRequests.AsNoTracking()
            .Where(g => g.TenantId == tenantId
                        && g.RecordType == "LEGAL_HOLD"
                        && g.IsGrantedOrHoldActive
                        && g.Status != "Released")
            .Select(g => g.SubjectId)
            .ToListAsync(ct);
        var holdSet = new HashSet<string>(activeHolds, StringComparer.OrdinalIgnoreCase);

        var processed = 0;
        var anonymized = 0;
        var blocked = 0;
        var skippedBoundary = 0;

        foreach (var req in requests)
        {
            processed++;

            if (holdSet.Contains(req.SubjectId))
            {
                req.Status = "BlockedByLegalHold";
                req.ProcessedBy = actor;
                req.UpdatedAt = asOfUtc;
                blocked++;
                continue;
            }

            if (req.RetainUntilUtc.HasValue && req.RetainUntilUtc.Value > asOfUtc)
            {
                skippedBoundary++;
                continue;
            }

            var subject = req.SubjectId.Trim();
            var anonTag = $"anon-{req.Id:N}"[..17];

            var matchingEmployees = await _db.Employees
                .Where(e => e.TenantId == tenantId && (e.Email == subject || e.Code == subject || e.PersonnelNumber == subject))
                .ToListAsync(ct);
            foreach (var e in matchingEmployees)
            {
                e.Email = $"{anonTag}@redacted.invalid";
                e.Name = "REDACTED";
                e.Mobile = "";
                e.UpdatedAt = asOfUtc;
            }

            var matchingCustomers = await _db.Customers
                .Where(c => c.TenantId == tenantId && (c.Code == subject || c.Name == subject || c.Phone == subject))
                .ToListAsync(ct);
            foreach (var c in matchingCustomers)
            {
                c.Name = "REDACTED";
                c.Phone = "";
                c.UpdatedAt = asOfUtc;
            }

            // H5/X1: the partner master is where personal data lives; posted
            // documents keep only references and are never edited.
            var matchingPartners = await _db.MasterBusinessPartners
                .Where(p => p.TenantId == tenantId && (p.Code == subject || p.Name == subject))
                .ToListAsync(ct);
            foreach (var p in matchingPartners)
            {
                p.Name = "REDACTED";
                p.TaxRegistrationNumber = "";
                p.HoldReason = null;
            }

            req.Status = "Completed";
            req.ProcessedBy = actor;
            req.UpdatedAt = asOfUtc;
            anonymized++;
        }

        await _db.SaveChangesAsync(ct);
        return new RetentionSweepResult(tenantId, asOfUtc, processed, anonymized, blocked, skippedBoundary);
    }
}
