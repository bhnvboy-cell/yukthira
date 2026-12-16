using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class StockMigrationServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static StockMigrationService CreateService(YuktiraDbContext db) =>
        new(db, new StockLedgerService(db));

    private static StockBalanceEntity Balance(Guid tenantId, string material, decimal qty) => new()
    {
        TenantId = tenantId, MaterialCode = material, MaterialName = "Widget", Plant = "1000",
        StorageLocation = "0001", BatchNumber = "", StockType = "Unrestricted", Quantity = qty, UOM = "EA"
    };

    [Fact]
    public async Task Backfill_SeedsLedgerFromBalances_AndReconciles()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.AddRange(Balance(tenantId, "MAT-1", 10m), Balance(tenantId, "MAT-2", 5m));
        await db.SaveChangesAsync();

        var result = await CreateService(db).BackfillFromBalancesAsync(tenantId, "admin");

        Assert.Equal(2, result.BackfilledPositions);
        Assert.Equal(15m, result.TotalQuantitySeeded);
        Assert.True(result.Reconciled, string.Join("; ", result.Drift));
        Assert.Empty(result.Drift);
        Assert.Equal(2, await db.StockMovements.CountAsync());
    }

    [Fact]
    public async Task Backfill_IsIdempotent()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.Add(Balance(tenantId, "MAT-1", 10m));
        await db.SaveChangesAsync();
        var svc = CreateService(db);

        await svc.BackfillFromBalancesAsync(tenantId, "admin");
        var second = await svc.BackfillFromBalancesAsync(tenantId, "admin");

        Assert.Equal(0, second.BackfilledPositions);
        Assert.Equal(1, second.SkippedPositions);
        Assert.Equal(1, await db.StockMovements.CountAsync());
    }

    [Fact]
    public async Task Backfill_SeedsOnlyTheDelta_WhenMovementsExist()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.Add(Balance(tenantId, "MAT-1", 10m));
        db.StockMovements.Add(new StockMovementEntity
        {
            TenantId = tenantId, MaterialCode = "MAT-1", MovementType = "101", Quantity = 4m,
            DocumentNumber = "GR-1", MovementNumber = "1", Status = "Posted"
        });
        await db.SaveChangesAsync();

        var result = await CreateService(db).BackfillFromBalancesAsync(tenantId, "admin");

        Assert.Equal(1, result.BackfilledPositions);
        Assert.Equal(6m, result.TotalQuantitySeeded);
        Assert.True(result.Reconciled, string.Join("; ", result.Drift));
    }

    [Fact]
    public async Task Backfill_NegativeBalance_SeedsIssueMovement()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.Add(Balance(tenantId, "MAT-1", -3m));
        await db.SaveChangesAsync();

        var result = await CreateService(db).BackfillFromBalancesAsync(tenantId, "admin");

        Assert.Equal(1, result.BackfilledPositions);
        var movement = await db.StockMovements.SingleAsync();
        Assert.Equal("562", movement.MovementType);
        Assert.Equal(3m, movement.Quantity);
        Assert.True(result.Reconciled);
    }

    [Fact]
    public async Task Backfill_IsTenantIsolated()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        db.StockBalances.Add(Balance(tenantA, "MAT-1", 10m));
        await db.SaveChangesAsync();

        var result = await CreateService(db).BackfillFromBalancesAsync(Guid.NewGuid(), "admin");

        Assert.Equal(0, result.MaterialsChecked);
        Assert.Empty(await db.StockMovements.ToListAsync());
    }
}
