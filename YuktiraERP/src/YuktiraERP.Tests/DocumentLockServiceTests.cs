using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DocumentLockServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Acquire_Then_Conflict_FromSecondUser()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-100", "alice");
        Assert.True(first.Acquired);

        var second = await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-100", "bob");
        Assert.False(second.Acquired);
        Assert.Equal("alice", second.LockedBy);
        Assert.Contains("locked by alice", second.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SameOwner_CanRenew()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-101", "alice");
        var again = await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-101", "alice");

        Assert.True(again.Acquired);
        Assert.Contains("renewed", again.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Release_ByOwner_Unlocks()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-102", "alice");
        Assert.True(await svc.ReleaseAsync(tenantId, "PurchaseOrder", "PO-102", "alice"));
        Assert.Null(await svc.GetLockAsync(tenantId, "PurchaseOrder", "PO-102"));

        var retake = await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-102", "bob");
        Assert.True(retake.Acquired);
    }

    [Fact]
    public async Task Release_ByOtherUser_Denied_UnlessForced()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-103", "alice");

        Assert.False(await svc.ReleaseAsync(tenantId, "PurchaseOrder", "PO-103", "bob"));
        Assert.NotNull(await svc.GetLockAsync(tenantId, "PurchaseOrder", "PO-103"));

        Assert.True(await svc.ReleaseAsync(tenantId, "PurchaseOrder", "PO-103", "admin", force: true, reason: "User left for the day"));
        Assert.Null(await svc.GetLockAsync(tenantId, "PurchaseOrder", "PO-103"));
    }

    [Fact]
    public async Task ExpiredLock_IsTakenOver()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        // Acquire with a negative timeout so it's already expired.
        await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-104", "alice", timeout: TimeSpan.FromSeconds(-5));

        var takeOver = await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-104", "bob");
        Assert.True(takeOver.Acquired);

        var info = await svc.GetLockAsync(tenantId, "PurchaseOrder", "PO-104");
        Assert.NotNull(info);
        Assert.Equal("bob", info!.LockedBy);
    }

    [Fact]
    public async Task GetLock_ReturnsOwnerAndExpiry()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantId, "InspectionLot", "IL-1", "carol", userId);

        var info = await svc.GetLockAsync(tenantId, "InspectionLot", "IL-1");
        Assert.NotNull(info);
        Assert.Equal("carol", info!.LockedBy);
        Assert.Equal(userId, info.LockedByUserId);
        Assert.True(info.ExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task Locks_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantA, "PurchaseOrder", "PO-105", "alice");
        var b = await svc.TryAcquireAsync(tenantB, "PurchaseOrder", "PO-105", "bob");

        Assert.True(b.Acquired);
    }

    [Fact]
    public async Task Renew_ByNonOwner_Fails()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenantId = Guid.NewGuid();

        await svc.TryAcquireAsync(tenantId, "PurchaseOrder", "PO-106", "alice");
        Assert.False(await svc.RenewAsync(tenantId, "PurchaseOrder", "PO-106", "bob"));
        Assert.True(await svc.RenewAsync(tenantId, "PurchaseOrder", "PO-106", "alice"));
    }
}
