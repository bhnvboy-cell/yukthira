using System.Collections.Concurrent;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class NumberRangeServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task GetNextNumberAsync_ReturnsSequentialNumbers()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();

        var n1 = await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        var n2 = await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        var n3 = await svc.GetNextNumberAsync(tenantId, "MM", "PO");

        Assert.Equal("PO2026000001", n1);
        Assert.Equal("PO2026000002", n2);
        Assert.Equal("PO2026000003", n3);
    }

    [Fact]
    public async Task GetNextNumberAsync_ParallelAssignment_NoDuplicates()
    {
        var tenantId = Guid.NewGuid();
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var results = new ConcurrentBag<string>();
        var tasks = new Task[50];
        var testLock = new object();

        for (int i = 0; i < tasks.Length; i++)
        {
            tasks[i] = Task.Run(async () =>
            {
                lock (testLock)
                {
                    var n = svc.GetNextNumberAsync(tenantId, "MM", "PO").GetAwaiter().GetResult();
                    results.Add(n);
                }
            });
        }

        await Task.WhenAll(tasks);

        Assert.Equal(50, results.Count);
        Assert.Equal(results.Count, results.Distinct().Count());

        // All numbers should be sequential 1..50
        var nums = results.Select(n => long.Parse(n[^6..])).OrderBy(x => x).ToList();
        for (int i = 0; i < nums.Count; i++)
        {
            Assert.Equal(i + 1, nums[i]);
        }
    }

    [Fact]
    public async Task GetNextNumberAsync_DifferentTenants_Isolated()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var a1 = await svc.GetNextNumberAsync(tenantA, "MM", "PO");
        var b1 = await svc.GetNextNumberAsync(tenantB, "MM", "PO");
        var a2 = await svc.GetNextNumberAsync(tenantA, "MM", "PO");

        Assert.Equal("PO2026000001", a1);
        Assert.Equal("PO2026000001", b1); // Same prefix, different tenant -> restarts at 1
        Assert.Equal("PO2026000002", a2);
    }

    [Fact]
    public async Task GetNextNumberAsync_DifferentModules_Isolated()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();

        var po1 = await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        var so1 = await svc.GetNextNumberAsync(tenantId, "SD", "SO");

        Assert.Equal("PO2026000001", po1);
        Assert.Equal("SO2026000001", so1);
    }

    [Fact]
    public async Task GetNextNumberAsync_WithFiscalYear_IncludesYear()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();

        var n = await svc.GetNextNumberAsync(tenantId, "MM", "PO", year: 2025);

        Assert.Equal("PO2025000001", n);
    }

    [Fact]
    public async Task ResetNumberAsync_ResetsSequence()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();

        await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        await svc.GetNextNumberAsync(tenantId, "MM", "PO");

        await svc.ResetNumberAsync(tenantId, "MM", "PO", 100);

        var n = await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        Assert.Equal("PO2026000100", n);
    }

    [Fact]
    public async Task GetCurrentNumberAsync_ReturnsCurrentValue()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();

        Assert.Equal(0, await svc.GetCurrentNumberAsync(tenantId, "MM", "PO"));

        await svc.GetNextNumberAsync(tenantId, "MM", "PO");
        Assert.Equal(1, await svc.GetCurrentNumberAsync(tenantId, "MM", "PO"));
    }

    [Fact]
    public async Task GetNextNumberAsync_ExhaustionBlock_Throws()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();
        var year = DateTime.UtcNow.Year;

        db.NumberRangeDefinitions.Add(new NumberRangeDefinitionEntity
        {
            TenantId = tenantId,
            Module = "MM",
            Prefix = "PO",
            Code = "PO",
            Name = "MM PO",
            NextNumber = 4,
            MaxNumber = 3,
            BlockAtExhaustion = true,
            FiscalYear = year
        });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.GetNextNumberAsync(tenantId, "MM", "PO"));
    }

    [Fact]
    public async Task GetStatusAsync_ReportsNearExhaustion()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);
        var tenantId = Guid.NewGuid();
        var year = DateTime.UtcNow.Year;

        db.NumberRangeDefinitions.Add(new NumberRangeDefinitionEntity
        {
            TenantId = tenantId,
            Module = "MM",
            Prefix = "PO",
            Code = "PO",
            Name = "MM PO",
            NextNumber = 85,
            MaxNumber = 100,
            WarningThresholdPercent = 80,
            FiscalYear = year
        });
        await db.SaveChangesAsync();

        var status = await svc.GetStatusAsync(tenantId, "MM", "PO");

        Assert.NotNull(status);
        Assert.True(status!.IsNearExhaustion);
        Assert.False(status.IsExhausted);
        Assert.Equal(100, status.MaxNumber);
    }

    [Fact]
    public async Task GetStatusAsync_NoDefinition_ReturnsNull()
    {
        using var db = CreateDb();
        var svc = new NumberRangeService(db);

        Assert.Null(await svc.GetStatusAsync(Guid.NewGuid(), "MM", "NONE"));
    }
}
