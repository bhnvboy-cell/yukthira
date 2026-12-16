using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class StockLedgerServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static StockMovementRequest Receipt(Guid tenantId, decimal qty, string doc = "GR-1", string mov = "M-1") => new()
    {
        TenantId = tenantId,
        MaterialCode = "MAT-1",
        MaterialName = "Widget",
        MovementType = "101",
        Quantity = qty,
        UOM = "EA",
        Plant = "1000",
        StorageLocation = "0001",
        UnitPrice = 10m,
        DocumentNumber = doc,
        MovementNumber = mov,
        PostedBy = "tester"
    };

    [Fact]
    public async Task Receipt_IncreasesOnHand_AndProjection()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        var r = await svc.PostMovementAsync(Receipt(tenantId, 10m));

        Assert.False(r.WasDuplicate);
        Assert.Equal(10m, r.StockAfter);
        Assert.Equal(10m, await svc.GetOnHandAsync(tenantId, "MAT-1"));
        Assert.Equal(10m, await db.StockBalances.SumAsync(b => b.Quantity));
    }

    [Fact]
    public async Task Issue_DecreasesOnHand()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        await svc.PostMovementAsync(Receipt(tenantId, 10m));
        var issue = await svc.PostMovementAsync(new StockMovementRequest
        {
            TenantId = tenantId,
            MaterialCode = "MAT-1",
            MaterialName = "Widget",
            MovementType = "201",
            Quantity = 4m,
            UOM = "EA",
            Plant = "1000",
            StorageLocation = "0001",
            DocumentNumber = "GI-1",
            MovementNumber = "M-2"
        });

        Assert.Equal(-4m, issue.SignedQuantity);
        Assert.Equal(6m, await svc.GetOnHandAsync(tenantId, "MAT-1"));
    }

    [Fact]
    public async Task DuplicateDocumentAndMovement_IsIdempotent()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.PostMovementAsync(Receipt(tenantId, 5m, "GR-9", "M-9"));
        var second = await svc.PostMovementAsync(Receipt(tenantId, 5m, "GR-9", "M-9"));

        Assert.False(first.WasDuplicate);
        Assert.True(second.WasDuplicate);
        Assert.Equal(5m, await svc.GetOnHandAsync(tenantId, "MAT-1"));
        Assert.Equal(1, await db.StockMovements.CountAsync());
    }

    [Fact]
    public async Task ZeroOrNegativeQuantity_IsRejected()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);

        await Assert.ThrowsAsync<ArgumentException>(
            () => svc.PostMovementAsync(Receipt(Guid.NewGuid(), 0m)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => svc.PostMovementAsync(Receipt(Guid.NewGuid(), -1m)));
    }

    [Fact]
    public async Task Reconcile_Consistent_WhenProjectionDerivedFromMovements()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        await svc.PostMovementAsync(Receipt(tenantId, 10m));
        await svc.PostMovementAsync(new StockMovementRequest
        {
            TenantId = tenantId, MaterialCode = "MAT-1", MovementType = "201", Quantity = 3m,
            Plant = "1000", StorageLocation = "0001", DocumentNumber = "GI-2", MovementNumber = "M-3"
        });

        var result = await svc.ReconcileAsync(tenantId);
        Assert.True(result.IsConsistent);
        Assert.Empty(result.Drift);
    }

    [Fact]
    public async Task Reconcile_DetectsDrift_WhenProjectionTampered()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        await svc.PostMovementAsync(Receipt(tenantId, 10m));

        // Simulate a legacy writer touching the projection directly.
        var balance = await db.StockBalances.FirstAsync();
        balance.Quantity = 99m;
        await db.SaveChangesAsync();

        var result = await svc.ReconcileAsync(tenantId);
        Assert.False(result.IsConsistent);
        var row = Assert.Single(result.Drift);
        Assert.Equal("MAT-1", row.MaterialCode);
        Assert.Equal(99m, row.ProjectedQuantity);
        Assert.Equal(10m, row.LedgerQuantity);
    }

    [Fact]
    public async Task Movements_AreInsertOnly_StockBeforeAndAfterRecorded()
    {
        using var db = CreateDb();
        var svc = new StockLedgerService(db);
        var tenantId = Guid.NewGuid();

        await svc.PostMovementAsync(Receipt(tenantId, 10m, "GR-1", "M-1"));
        await svc.PostMovementAsync(Receipt(tenantId, 5m, "GR-2", "M-2"));

        var movements = await db.StockMovements.OrderBy(m => m.MovementDate).ThenBy(m => m.CreatedAt).ToListAsync();
        Assert.Equal(2, movements.Count);
        Assert.Equal(0m, movements[0].StockBefore);
        Assert.Equal(10m, movements[0].StockAfter);
        Assert.Equal(10m, movements[1].StockBefore);
        Assert.Equal(15m, movements[1].StockAfter);
    }
}
