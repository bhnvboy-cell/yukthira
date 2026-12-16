using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class ValueHelpService : IValueHelpService
{
    private readonly YuktiraDbContext _db;

    public ValueHelpService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<ValueHelpItem>> SearchAsync(Guid tenantId, string kind, string? query = null,
        int limit = 20, CancellationToken ct = default)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant();
        var items = await LoadKindAsync(tenantId, k, ct);

        if (!string.IsNullOrWhiteSpace(query))
        {
            var q = query.Trim();
            items = items.Where(i =>
                i.Value.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Label.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return items.Take(Math.Clamp(limit, 1, 200)).ToList();
    }

    private async Task<List<ValueHelpItem>> LoadKindAsync(Guid tenantId, string k, CancellationToken ct)
    {
        async Task<List<ValueHelpItem>> ScopedOrFallback(
            IQueryable<ValueHelpItem> scoped, IQueryable<ValueHelpItem> fallback)
        {
            var list = await scoped.ToListAsync(ct);
            return list.Count > 0 ? list : await fallback.ToListAsync(ct);
        }

        return k switch
        {
            "materials" => await ScopedOrFallback(
                _db.MaterialMasters.OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.UOM, false)),
                _db.MaterialMasters.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.UOM, false))),
            "vendors" => await ScopedOrFallback(
                _db.Vendors.OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, "", false)),
                _db.Vendors.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, "", false))),
            "customers" => await ScopedOrFallback(
                _db.Customers.OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, "", false)),
                _db.Customers.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, "", false))),
            "lots" => await ScopedOrFallback(
                _db.InspectionLots.OrderByDescending(x => x.CreatedAt).Take(100)
                    .Select(x => new ValueHelpItem(x.LotNumber, x.LotNumber + " - " + x.MaterialName, x.MaterialName, x.Status, false)),
                _db.InspectionLots.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.CreatedAt).Take(100)
                    .Select(x => new ValueHelpItem(x.LotNumber, x.LotNumber + " - " + x.MaterialName, x.MaterialName, x.Status, false))),
            "plans" => await _db.InspectionPlans.OrderBy(x => x.PlanId).Take(100)
                .Select(x => new ValueHelpItem(x.PlanId, x.PlanId + " - " + x.MaterialName, x.MaterialName, x.Status, false))
                .ToListAsync(ct),
            "batches" => await ScopedOrFallback(
                _db.Batches.OrderByDescending(x => x.ManufacturingDate).Take(100)
                    .Select(x => new ValueHelpItem(x.BatchNumber, x.BatchNumber + " - " + x.MaterialName, x.MaterialName, x.UnitOfMeasure, false)),
                _db.Batches.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.ManufacturingDate).Take(100)
                    .Select(x => new ValueHelpItem(x.BatchNumber, x.BatchNumber + " - " + x.MaterialName, x.MaterialName, x.UnitOfMeasure, false))),
            "storagelocations" => (await _db.StorageLocations.OrderBy(x => x.Code).Take(100)
                .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Type, false))
                .ToListAsync(ct)) is { Count: > 0 } sls
                ? sls
                : new List<ValueHelpItem>
                {
                    new("0001", "0001 - Main Warehouse", "Main Warehouse", "General"),
                    new("SL01", "SL01 - Raw Material Store", "Raw Material Store", "Raw Materials"),
                    new("SL02", "SL02 - Quality Inspection Store", "Quality Inspection Store", "QI Stock"),
                    new("SL03", "SL03 - Finished Goods Store", "Finished Goods Store", "Finished Goods"),
                    new("SL04", "SL04 - Quarantine / Blocked Store", "Quarantine / Blocked Store", "Quarantine")
                },
            "costcenters" => await _db.CostCenters.OrderBy(x => x.Code).Take(100)
                .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Department, false))
                .ToListAsync(ct),
            "workcenters" => await ScopedOrFallback(
                _db.WorkCenters.OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Department, false)),
                _db.WorkCenters.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Department, false))),
            "employees" => await ScopedOrFallback(
                _db.Employees.OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Department, false)),
                _db.Employees.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderBy(x => x.Code).Take(100)
                    .Select(x => new ValueHelpItem(x.Code, x.Code + " - " + x.Name, x.Name, x.Department, false))),
            "accounts" => await _db.Accounts.OrderBy(x => x.AccountCode).Take(100)
                .Select(x => new ValueHelpItem(x.AccountCode, x.AccountCode + " - " + x.AccountName, x.AccountName, x.Type, false))
                .ToListAsync(ct),
            "purchaseorders" => await ScopedOrFallback(
                _db.PurchaseOrders.OrderByDescending(x => x.Date).Take(100)
                    .Select(x => new ValueHelpItem(x.PoNumber, x.PoNumber + " - " + x.VendorName, x.VendorName, x.Status, false)),
                _db.PurchaseOrders.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.Date).Take(100)
                    .Select(x => new ValueHelpItem(x.PoNumber, x.PoNumber + " - " + x.VendorName, x.VendorName, x.Status, false))),
            "salesorders" => await ScopedOrFallback(
                _db.SalesOrders.OrderByDescending(x => x.CreatedAt).Take(100)
                    .Select(x => new ValueHelpItem(x.OrderNumber, x.OrderNumber + " - " + x.CustomerName, x.CustomerName, x.Status, false)),
                _db.SalesOrders.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.CreatedAt).Take(100)
                    .Select(x => new ValueHelpItem(x.OrderNumber, x.OrderNumber + " - " + x.CustomerName, x.CustomerName, x.Status, false))),
            "plants" => new List<ValueHelpItem>
            {
                new("1000", "1000 - Manufacturing Plant", "Manufacturing Plant", ""),
                new("2000", "2000 - Warehouse Plant", "Warehouse Plant", ""),
                new("3000", "3000 - Quality Plant", "Quality Plant", "")
            },
            _ => new List<ValueHelpItem>()
        };
    }

    public async Task RecordUsageAsync(Guid tenantId, string userId, string kind, string value,
        string label = "", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(value)) return;

        var entry = await _db.ValueHelpUsages.FirstOrDefaultAsync(u =>
            u.TenantId == tenantId && u.UserId == userId && u.Kind == kind && u.Value == value, ct);
        if (entry == null)
        {
            _db.ValueHelpUsages.Add(new Data.Entities.ValueHelpUsageEntity
            {
                TenantId = tenantId,
                UserId = userId,
                Kind = kind,
                Value = value,
                Label = label,
                LastUsedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            entry.LastUsedAtUtc = DateTime.UtcNow;
            if (!string.IsNullOrEmpty(label)) entry.Label = label;
        }
        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<ValueHelpItem>> GetRecentAsync(Guid tenantId, string userId, string kind, int count = 10)
    {
        return await _db.ValueHelpUsages.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.UserId == userId && u.Kind == kind)
            .OrderByDescending(u => u.LastUsedAtUtc)
            .Take(Math.Clamp(count, 1, 50))
            .Select(u => new ValueHelpItem(u.Value, u.Label, u.Label, "", u.IsFavorite))
            .ToListAsync();
    }

    public async Task<List<ValueHelpItem>> GetFavoritesAsync(Guid tenantId, string userId, string kind)
    {
        return await _db.ValueHelpUsages.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.UserId == userId && u.Kind == kind && u.IsFavorite)
            .OrderByDescending(u => u.LastUsedAtUtc)
            .Select(u => new ValueHelpItem(u.Value, u.Label, u.Label, "", true))
            .ToListAsync();
    }

    public async Task<bool> ToggleFavoriteAsync(Guid tenantId, string userId, string kind, string value,
        string label = "", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(value)) return false;

        var entry = await _db.ValueHelpUsages.FirstOrDefaultAsync(u =>
            u.TenantId == tenantId && u.UserId == userId && u.Kind == kind && u.Value == value, ct);
        if (entry == null)
        {
            entry = new Data.Entities.ValueHelpUsageEntity
            {
                TenantId = tenantId,
                UserId = userId,
                Kind = kind,
                Value = value,
                Label = label,
                IsFavorite = true,
                LastUsedAtUtc = DateTime.UtcNow
            };
            _db.ValueHelpUsages.Add(entry);
        }
        else
        {
            entry.IsFavorite = !entry.IsFavorite;
        }
        await _db.SaveChangesAsync(ct);
        return entry.IsFavorite;
    }
}
