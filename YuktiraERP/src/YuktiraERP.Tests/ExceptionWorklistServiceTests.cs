using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ExceptionWorklistServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Raise_CreatesOpenItem()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantId = Guid.NewGuid();

        var item = await svc.RaiseAsync(tenantId, "GR:GR-1:no-plan", "MissingInspectionPlan", "High",
            "QM", "GoodsReceipt", "GR-1", "GR without inspection plan", owner: "qm-clerk");

        Assert.Equal("Open", item.Status);
        Assert.Equal("High", item.Severity);
        Assert.Equal(0, item.RetryCount);
    }

    [Fact]
    public async Task Raise_SameKeyWhileOpen_ReturnsSameItem()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.RaiseAsync(tenantId, "K-1", "T", "Low", "MM", "PO", "PO-1", "d");
        var second = await svc.RaiseAsync(tenantId, "K-1", "T", "Low", "MM", "PO", "PO-1", "d");

        Assert.Equal(first.Id, second.Id);
        Assert.Single(await svc.ListAsync(tenantId));
    }

    [Fact]
    public async Task Raise_SameKeyAfterResolve_CreatesNewItem()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.RaiseAsync(tenantId, "K-2", "T", "Low", "MM", "PO", "PO-2", "d");
        await svc.ResolveAsync(tenantId, first.Id, "fixed", "admin");
        var second = await svc.RaiseAsync(tenantId, "K-2", "T", "Low", "MM", "PO", "PO-2", "d");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, (await svc.ListAsync(tenantId)).Count);
    }

    [Fact]
    public async Task RecordRetry_BumpsCountAndStatus()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantId = Guid.NewGuid();

        var item = await svc.RaiseAsync(tenantId, "K-3", "T", "Medium", "FI", "Journal", "J-1", "posting failed");
        Assert.True(await svc.RecordRetryAsync(tenantId, item.Id, "job"));
        Assert.True(await svc.RecordRetryAsync(tenantId, item.Id, "job"));

        var listed = (await svc.ListAsync(tenantId, status: "InProgress")).Single();
        Assert.Equal(2, listed.RetryCount);
        Assert.NotNull(listed.LastRetriedAtUtc);
    }

    [Fact]
    public async Task List_FiltersByStatusAndModule()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantId = Guid.NewGuid();

        await svc.RaiseAsync(tenantId, "A", "T", "Low", "MM", "PO", "1", "d");
        var qm = await svc.RaiseAsync(tenantId, "B", "T", "High", "QM", "Lot", "2", "d");
        await svc.ResolveAsync(tenantId, qm.Id, "ok", "admin");

        Assert.Single(await svc.ListAsync(tenantId, module: "MM"));
        Assert.Single(await svc.ListAsync(tenantId, status: "Resolved"));
    }

    [Fact]
    public async Task Items_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.RaiseAsync(tenantA, "K", "T", "Low", "MM", "PO", "1", "d");

        Assert.Single(await svc.ListAsync(tenantA));
        Assert.Empty(await svc.ListAsync(tenantB));
    }

    [Fact]
    public async Task Resolve_UnknownItem_ReturnsFalse()
    {
        using var db = CreateDb();
        var svc = new ExceptionWorklistService(db);

        Assert.False(await svc.ResolveAsync(Guid.NewGuid(), Guid.NewGuid(), "x", "a"));
        Assert.False(await svc.RecordRetryAsync(Guid.NewGuid(), Guid.NewGuid(), "a"));
    }
}
