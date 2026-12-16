using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ProductionConfirmationServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static ProductionConfirmationService CreateService(YuktiraDbContext db) =>
        new(db, new StockLedgerService(db), new UniversalJournalService(db), new AccountDeterminationService(db));

    private static async Task<(Guid TenantId, ProductionOrderEntity Order)> SeedAsync(YuktiraDbContext db)
    {
        var tenantId = Guid.NewGuid();
        var order = new ProductionOrderEntity
        {
            TenantId = tenantId,
            OrderNumber = "PROD-1",
            MaterialCode = "FG-1",
            ProductName = "Finished Good",
            Quantity = 10,
            BaseUOM = "EA",
            Plant = "1000",
            StorageLocation = "FG01",
            PlannedCost = 200m,
            Status = "RELEASED"
        };
        db.ProductionOrders.Add(order);
        db.BillOfMaterials.AddRange(
            new BillOfMaterialEntity { TenantId = tenantId, MaterialCode = "FG-1", ComponentCode = "RM-1", ComponentName = "Steel", Quantity = 2, BaseQuantity = 1, UOM = "KG", Status = "Active", BOMUsage = "Production" },
            new BillOfMaterialEntity { TenantId = tenantId, MaterialCode = "FG-1", ComponentCode = "RM-2", ComponentName = "Bolt", Quantity = 4, BaseQuantity = 1, UOM = "EA", Status = "Active", BOMUsage = "Production" });
        db.MaterialMasters.AddRange(
            new MaterialMasterEntity { TenantId = tenantId, Code = "RM-1", Name = "Steel", UOM = "KG", Price = 10m },
            new MaterialMasterEntity { TenantId = tenantId, Code = "RM-2", Name = "Bolt", UOM = "EA", Price = 2m });
        await db.SaveChangesAsync();
        return (tenantId, order);
    }

    [Fact]
    public async Task Backflush_ConsumesComponents_ReceivesProduct_AndPostsBalancedJournal()
    {
        using var db = CreateDb();
        var (tenantId, order) = await SeedAsync(db);

        var result = await CreateService(db).PostConfirmationAsync(tenantId, order.Id, 5m, 0m, "worker");

        Assert.True(result.Success, string.Join("; ", result.Messages));
        Assert.Equal(5m, result.ProductReceived);
        // 5 EA yield → 2 KG/EA * 5 = 10 KG steel @10 = 100; 4 EA * 5 = 20 bolts @2 = 40 → 140
        Assert.Equal(140m, result.ComponentsConsumed);

        var movements = await db.StockMovements.ToListAsync();
        Assert.Equal(3, movements.Count);
        Assert.Equal(2, movements.Count(m => m.MovementType == "261"));
        Assert.Single(movements.Where(m => m.MovementType == "101"));

        var journal = await db.UniversalJournals.ToListAsync();
        Assert.Equal(journal.Sum(j => j.DebitAmount), journal.Sum(j => j.CreditAmount));

        var updated = await db.ProductionOrders.FindAsync(order.Id);
        Assert.Equal(5m, updated!.YieldQty);
        Assert.Equal(140m, updated.ActualCost);
        Assert.Equal("PARTIALLY_CONFIRMED", updated.Status);
        Assert.Single(await db.OrderConfirmations.ToListAsync());
    }

    [Fact]
    public async Task DuplicateConfirmationNumber_DoesNotDoublePost()
    {
        using var db = CreateDb();
        var (tenantId, order) = await SeedAsync(db);
        var svc = CreateService(db);

        var first = await svc.PostConfirmationAsync(tenantId, order.Id, 5m, 0m, "worker", "CONF-X");
        var replay = await svc.PostConfirmationAsync(tenantId, order.Id, 5m, 0m, "worker", "CONF-X");

        Assert.True(first.Success);
        Assert.True(replay.WasDuplicate);
        Assert.Equal(3, await db.StockMovements.CountAsync());
        Assert.Single(await db.OrderConfirmations.ToListAsync());
    }

    [Fact]
    public async Task FullYield_ClosesProductionOrder()
    {
        using var db = CreateDb();
        var (tenantId, order) = await SeedAsync(db);

        await CreateService(db).PostConfirmationAsync(tenantId, order.Id, 10m, 0m, "worker");

        Assert.Equal("CONFIRMED", (await db.ProductionOrders.FindAsync(order.Id))!.Status);
    }

    [Fact]
    public async Task NoBom_IsRejected_WithoutPostings()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var order = new ProductionOrderEntity { TenantId = tenantId, OrderNumber = "PROD-X", MaterialCode = "NO-BOM", Quantity = 1 };
        db.ProductionOrders.Add(order);
        await db.SaveChangesAsync();

        var result = await CreateService(db).PostConfirmationAsync(tenantId, order.Id, 1m, 0m, "worker");

        Assert.False(result.Success);
        Assert.Contains("No active BOM", result.Messages[0]);
        Assert.Empty(await db.StockMovements.ToListAsync());
    }

    [Fact]
    public async Task ForeignTenantOrder_IsRejected()
    {
        using var db = CreateDb();
        var (tenantId, order) = await SeedAsync(db);

        var result = await CreateService(db).PostConfirmationAsync(Guid.NewGuid(), order.Id, 1m, 0m, "worker");

        Assert.False(result.Success);
        Assert.Contains("not found", result.Messages[0]);
    }

    [Fact]
    public async Task ZeroYield_IsRejected()
    {
        using var db = CreateDb();
        var (tenantId, order) = await SeedAsync(db);

        var result = await CreateService(db).PostConfirmationAsync(tenantId, order.Id, 0m, 0m, "worker");

        Assert.False(result.Success);
        Assert.Contains("positive", result.Messages[0]);
    }
}
