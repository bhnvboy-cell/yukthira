using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class DuplicateDetectionService : IDuplicateDetectionService
{
    private readonly YuktiraDbContext _db;

    public DuplicateDetectionService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<DuplicateCheckResult> CheckInvoiceAsync(Guid tenantId, string invoiceNumber,
        string vendorName, decimal amount, CancellationToken ct = default)
    {
        var matches = new List<DuplicateMatch>();

        var existing = await _db.InvoiceVerifications.AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Status != "Cancelled")
            .ToListAsync(ct);

        foreach (var inv in existing)
        {
            if (!string.IsNullOrWhiteSpace(invoiceNumber) &&
                string.Equals(inv.InvoiceNumber, invoiceNumber, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(new("Invoice", inv.Id, inv.InvoiceNumber, "Same invoice number"));
            }
            else if (inv.Amount == amount && !string.IsNullOrWhiteSpace(vendorName) &&
                     string.Equals(inv.VendorName, vendorName, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(new("Invoice", inv.Id, inv.InvoiceNumber, "Same vendor and amount"));
            }
        }

        return await BuildResultAsync(tenantId, "invoice", matches, ct);
    }

    public async Task<DuplicateCheckResult> CheckPartnerAsync(Guid tenantId, string name, string? taxId = null,
        CancellationToken ct = default)
    {
        var matches = new List<DuplicateMatch>();

        var vendors = await _db.Vendors.AsNoTracking()
            .Where(v => v.TenantId == tenantId).ToListAsync(ct);
        foreach (var v in vendors)
        {
            if (string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
                matches.Add(new("Vendor", v.Id, v.Code, "Same vendor name"));
            else if (!string.IsNullOrWhiteSpace(taxId) &&
                     string.Equals(v.TaxId, taxId, StringComparison.OrdinalIgnoreCase))
                matches.Add(new("Vendor", v.Id, v.Code, "Same tax id"));
        }

        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId).ToListAsync(ct);
        foreach (var c in customers.Where(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
            matches.Add(new("Customer", c.Id, c.Code, "Same customer name"));

        return await BuildResultAsync(tenantId, "partner", matches, ct);
    }

    public async Task<DuplicateCheckResult> CheckMaterialAsync(Guid tenantId, string name,
        CancellationToken ct = default)
    {
        var matches = await _db.MaterialMasters.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.Name == name)
            .Select(m => new DuplicateMatch("Material", m.Id, m.Code, "Same material name"))
            .ToListAsync(ct);

        return await BuildResultAsync(tenantId, "material", matches, ct);
    }

    public async Task<Guid> RecordOverrideAsync(Guid tenantId, string entityType, string businessKey,
        string reason, string actor, CancellationToken ct = default)
    {
        var entry = new AuditLogEntity
        {
            TenantId = tenantId,
            UserName = actor,
            ModuleName = "MasterData",
            EntityName = entityType,
            ActionType = "DUPLICATE_OVERRIDE",
            Description = $"Duplicate warning overridden for {businessKey}: {reason}",
            NewValues = $"{{\"businessKey\":\"{businessKey}\",\"reason\":\"{reason}\"}}",
            Timestamp = DateTime.UtcNow
        };
        _db.AuditLogs.Add(entry);
        await _db.SaveChangesAsync(ct);
        return entry.Id;
    }

    private async Task<DuplicateCheckResult> BuildResultAsync(Guid tenantId, string entityType,
        List<DuplicateMatch> matches, CancellationToken ct)
    {
        var policy = await _db.SystemConfigs.AsNoTracking()
            .Where(c => c.Key == $"dup.policy.{entityType}")
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);
        policy = string.Equals(policy, "BLOCK", StringComparison.OrdinalIgnoreCase) ? "BLOCK" : "WARN";

        return new DuplicateCheckResult(matches.Count > 0, policy, matches);
    }
}
