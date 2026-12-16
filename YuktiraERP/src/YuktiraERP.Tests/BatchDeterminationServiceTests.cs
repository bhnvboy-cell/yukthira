using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class BatchDeterminationServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Fefo_AllocatesEarliestExpiryFirst()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Batches.AddRange(
            new BatchEntity { TenantId = tenantId, BatchNumber = "B-LATE", ExpiryDate = new DateTime(2027, 6, 1) },
            new BatchEntity { TenantId = tenantId, BatchNumber = "B-SOON", ExpiryDate = new DateTime(2027, 1, 1) },
            new BatchEntity { TenantId = tenantId, BatchNumber = "B-NOEXP" });
        db.StockBalances.AddRange(
            Balance(tenantId, "B-LATE", 10m),
            Balance(tenantId, "B-SOON", 10m),
            Balance(tenantId, "B-NOEXP", 10m));
        await db.SaveChangesAsync();

        var result = await new BatchDeterminationService(db)
            .DetermineFefoAsync(tenantId, "MAT-1", "1000", 15m);

        Assert.True(result.Fulfilled);
        Assert.Equal(2, result.Allocations.Count);
        Assert.Equal("B-SOON", result.Allocations[0].BatchNumber);
        Assert.Equal(10m, result.Allocations[0].Quantity);
        Assert.Equal("B-LATE", result.Allocations[1].BatchNumber);
        Assert.Equal(5m, result.Allocations[1].Quantity);
    }

    [Fact]
    public async Task Fefo_Shortage_ReportsNotFulfilled()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.Add(Balance(tenantId, "B-1", 4m));
        await db.SaveChangesAsync();

        var result = await new BatchDeterminationService(db)
            .DetermineFefoAsync(tenantId, "MAT-1", "1000", 10m);

        Assert.False(result.Fulfilled);
        Assert.Equal(4m, result.AllocatedQuantity);
        Assert.Single(result.Allocations);
    }

    [Fact]
    public async Task Fefo_IgnoresBlockedAndQualityStock()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.StockBalances.AddRange(
            Balance(tenantId, "B-OK", 5m),
            Balance(tenantId, "B-QI", 100m, "QualityInspection"),
            Balance(tenantId, "B-BL", 100m, "Blocked"));
        await db.SaveChangesAsync();

        var result = await new BatchDeterminationService(db)
            .DetermineFefoAsync(tenantId, "MAT-1", "1000", 10m);

        Assert.False(result.Fulfilled);
        Assert.All(result.Allocations, a => Assert.Equal("B-OK", a.BatchNumber));
    }

    [Fact]
    public async Task Fefo_IsTenantAndPlantScoped()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        db.StockBalances.AddRange(
            Balance(tenantA, "B-A", 100m, plant: "1000"),
            Balance(tenantA, "B-P2", 100m, plant: "2000"),
            Balance(Guid.NewGuid(), "B-OTHER", 100m, plant: "1000"));
        await db.SaveChangesAsync();

        var result = await new BatchDeterminationService(db)
            .DetermineFefoAsync(tenantA, "MAT-1", "1000", 5m);

        Assert.True(result.Fulfilled);
        Assert.Single(result.Allocations);
        Assert.Equal("B-A", result.Allocations[0].BatchNumber);
    }

    [Fact]
    public async Task Fefo_ZeroQuantity_ReturnsTriviallyFulfilled()
    {
        using var db = CreateDb();
        var result = await new BatchDeterminationService(db)
            .DetermineFefoAsync(Guid.NewGuid(), "MAT-1", "1000", 0m);

        Assert.True(result.Fulfilled);
        Assert.Empty(result.Allocations);
    }

    private static StockBalanceEntity Balance(Guid tenantId, string batch, decimal qty,
        string stockType = "Unrestricted", string plant = "1000") => new()
    {
        TenantId = tenantId,
        MaterialCode = "MAT-1",
        MaterialName = "Widget",
        Plant = plant,
        StorageLocation = "0001",
        BatchNumber = batch,
        StockType = stockType,
        Quantity = qty,
        UOM = "EA",
        UnitPrice = 10m
    };
}
