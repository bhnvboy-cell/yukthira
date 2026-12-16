using HotChocolate;
using HotChocolate.Data;
using HotChocolate.Types;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.GraphQL;

public class Query
{
    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<MaterialMasterEntity> GetMaterials([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.MaterialMasters.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<CustomerEntity> GetCustomers([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.Customers.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<VendorEntity> GetVendors([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.Vendors.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<SalesOrderEntity> GetSalesOrders([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.SalesOrders.Include(s => s.Lines).AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    public async Task<SalesOrderEntity?> GetSalesOrderByIdAsync(
        Guid id, [Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => await db.SalesOrders.Include(s => s.Lines).AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && s.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<PurchaseOrderEntity> GetPurchaseOrders([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.PurchaseOrders.Include(p => p.Items).AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    public async Task<PurchaseOrderEntity?> GetPurchaseOrderByIdAsync(
        Guid id, [Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => await db.PurchaseOrders.Include(p => p.Items).AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<ProductionOrderEntity> GetProductionOrders([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.ProductionOrders.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    public async Task<ProductionOrderEntity?> GetProductionOrderByIdAsync(
        Guid id, [Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => await db.ProductionOrders.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<StockItemEntity> GetStockItems([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.StockItems.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<StockMovementEntity> GetStockMovements([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.StockMovements.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<BatchEntity> GetBatches([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.Batches.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<QualityNotificationEntity> GetQualityNotifications([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.QualityNotifications.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<InspectionLotEntity> GetInspectionLots([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.InspectionLots.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<UniversalJournalEntity> GetJournalEntries([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.UniversalJournals.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<MaintenanceOrderEntity> GetMaintenanceOrders([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.MaintenanceOrders.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<EquipmentEntity> GetEquipments([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.Equipments.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<WavePickEntity> GetWavePicks([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.WavePicks.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<VelocitySlottingEntity> GetVelocitySlottings([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.VelocitySlottings.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<BinMasterEntity> GetBinMasters([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.BinMasters.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<ImmutableAuditTrailEntity> GetAuditTrails([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.ImmutableAuditTrails.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<SoxViolationEntity> GetSoxViolations([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.SoxViolations.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<AiForecastEntity> GetAiForecasts([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.AiForecasts.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    [UsePaging(IncludeTotalCount = true, MaxPageSize = 200, DefaultPageSize = 50)]
    [UseFiltering]
    [UseSorting]
    public IQueryable<AiAnomalyEntity> GetAiAnomalies([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
        => db.AiAnomalies.AsNoTracking().Where(x => x.TenantId == tenant.TenantId);

    public async Task<DashboardSummaryType> GetDashboardAsync([Service] YuktiraDbContext db, [Service] ITenantContext tenant)
    {
        var tid = tenant.TenantId;
        var materials = await db.MaterialMasters.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var stockItems = await db.StockItems.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var salesOrders = await db.SalesOrders.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var purchaseOrders = await db.PurchaseOrders.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var prodOrders = await db.ProductionOrders.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var qmLots = await db.InspectionLots.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var journalEntries = await db.UniversalJournals.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();
        var movements = await db.StockMovements.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync();

        var totalStockValue = stockItems.Sum(s => s.Value);
        var lowStock = stockItems.Where(s => s.Quantity <= s.MinStock).ToList();
        var totalRevenue = salesOrders.Sum(o => o.Amount);
        var pendingOrders = salesOrders.Count(o => o.Status == "Pending");
        var completedOrders = salesOrders.Count(o => o.Status == "Completed" || o.Status == "Delivered");
        var prodInProgress = prodOrders.Count(o => o.Status == "IN_PROGRESS");
        var prodCompleted = prodOrders.Count(o => o.Status == "COMPLETED");
        var totalDebits = journalEntries.Sum(j => j.DebitAmount);
        var totalCredits = journalEntries.Sum(j => j.CreditAmount);
        var passedLots = qmLots.Sum(l => l.Passed);
        var totalInspected = qmLots.Sum(l => l.Inspected);

        return new DashboardSummaryType
        {
            Kpis = new List<DashboardKpiType>
            {
                new() { Name = "Total Materials", Value = materials.Count, Unit = "count", Trend = "up" },
                new() { Name = "Stock Value", Value = totalStockValue, Unit = "INR", Trend = "up" },
                new() { Name = "Total Revenue", Value = totalRevenue, Unit = "INR", Trend = "up" },
                new() { Name = "Open Orders", Value = pendingOrders, Unit = "count", Trend = pendingOrders > 10 ? "down" : "up" },
                new() { Name = "Production Active", Value = prodInProgress, Unit = "count", Trend = "up" },
                new() { Name = "QM Pass Rate", Value = totalInspected > 0 ? Math.Round((decimal)passedLots / totalInspected * 100, 1) : 0, Unit = "%", Trend = "up" },
                new() { Name = "Journal Entries", Value = journalEntries.Count, Unit = "count", Trend = "up" },
                new() { Name = "Stock Movements", Value = movements.Count, Unit = "count", Trend = "up" },
            },
            Inventory = new InventorySummaryType
            {
                TotalMaterials = materials.Count,
                TotalStockValue = totalStockValue,
                LowStockCount = lowStock.Count,
                LowStockItems = lowStock.Take(10).Select(s => new StockItemEntity
                {
                    MaterialName = s.MaterialName,
                    Quantity = s.Quantity,
                    UOM = s.UOM,
                    Value = s.Value,
                    Bin = s.Bin,
                    Lot = s.Lot
                }).ToList()
            },
            Sales = new SalesSummaryType
            {
                TotalOrders = salesOrders.Count,
                TotalRevenue = totalRevenue,
                AverageOrderValue = salesOrders.Count > 0 ? totalRevenue / salesOrders.Count : 0,
                PendingOrders = pendingOrders,
                CompletedOrders = completedOrders
            },
            Production = new ProductionSummaryType
            {
                TotalOrders = prodOrders.Count,
                PlannedOrders = prodOrders.Count(o => o.Status == "PLANNED"),
                InProgressOrders = prodInProgress,
                CompletedOrders = prodCompleted,
                TotalPlannedCost = prodOrders.Sum(o => o.PlannedCost),
                TotalActualCost = prodOrders.Sum(o => o.ActualCost),
                CostVariance = prodOrders.Sum(o => o.PlannedCost - o.ActualCost)
            },
            Quality = new QualitySummaryType
            {
                TotalLots = qmLots.Count,
                PendingInspection = qmLots.Count(l => l.Status == "Pending"),
                PassedLots = passedLots,
                FailedLots = qmLots.Sum(l => l.Failed),
                PassRate = totalInspected > 0 ? Math.Round((decimal)passedLots / totalInspected * 100, 1) : 0
            },
            Procurement = new ProcurementSummaryType
            {
                TotalPOs = purchaseOrders.Count,
                TotalValue = purchaseOrders.Sum(p => p.Amount),
                PendingGR = purchaseOrders.Count(p => p.Status == "Pending"),
                PendingIR = purchaseOrders.Count(p => p.Status == "GR Done")
            },
            Financial = new FinancialSummaryType
            {
                TotalDebits = totalDebits,
                TotalCredits = totalCredits,
                NetBalance = totalDebits - totalCredits,
                JournalEntries = journalEntries.Count,
                PostedEntries = journalEntries.Count(j => j.Status == "Posted")
            },
            GeneratedAt = DateTime.UtcNow
        };
    }

    public async Task<List<MaterialStockAlertType>> GetStockAlertsAsync(
        [Service] YuktiraDbContext db, [Service] ITenantContext tenant)
    {
        var stockItems = await db.StockItems.AsNoTracking()
            .Where(x => x.TenantId == tenant.TenantId)
            .ToListAsync();
        return stockItems
            .Where(s => s.Quantity <= s.MinStock || s.Quantity >= s.MaxStock)
            .Select(s => new MaterialStockAlertType
            {
                MaterialCode = s.Bin,
                MaterialName = s.MaterialName,
                CurrentStock = s.Quantity,
                MinStock = s.MinStock,
                MaxStock = s.MaxStock,
                AlertLevel = s.Quantity <= s.MinStock ? "LOW" : "OVER"
            })
            .ToList();
    }
}
