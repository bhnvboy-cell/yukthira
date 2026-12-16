using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ApprovalServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task MakerChecker_RequestorCannotApproveOwnRequest()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);
        var tenantId = Guid.NewGuid();
        var maker = Guid.NewGuid();

        var requestId = await svc.CreateApprovalRequestAsync(tenantId, "MM", "PurchaseOrder", "PO-1", "PO-1", 1000m, maker);

        Assert.False(await svc.ApproveAsync(requestId, maker, "self approval"));
        Assert.Empty(await db.ApprovalSteps.ToListAsync());
    }

    [Fact]
    public async Task RequestorCannotRejectOwnRequest()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);
        var maker = Guid.NewGuid();
        var requestId = await svc.CreateApprovalRequestAsync(Guid.NewGuid(), "MM", "PO", "PO-2", "PO-2", 10m, maker);

        Assert.False(await svc.RejectAsync(requestId, maker, "nope"));
        Assert.Equal("Pending", (await db.ApprovalRequests.FindAsync(requestId))!.Status);
    }

    [Fact]
    public async Task ThreeDistinctApprovers_CompleteRequest()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);
        var maker = Guid.NewGuid();
        var requestId = await svc.CreateApprovalRequestAsync(Guid.NewGuid(), "FI", "Journal", "J-1", "J-1", 500m, maker);

        Assert.True(await svc.ApproveAsync(requestId, Guid.NewGuid()));
        Assert.Equal("Pending", (await db.ApprovalRequests.FindAsync(requestId))!.Status);
        Assert.True(await svc.ApproveAsync(requestId, Guid.NewGuid()));
        Assert.True(await svc.ApproveAsync(requestId, Guid.NewGuid()));
        Assert.Equal("Approved", (await db.ApprovalRequests.FindAsync(requestId))!.Status);
    }

    [Fact]
    public async Task SameApprover_CannotClearTwoLevels()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);
        var requestId = await svc.CreateApprovalRequestAsync(Guid.NewGuid(), "MM", "PO", "PO-3", "PO-3", 1m, Guid.NewGuid());
        var approver = Guid.NewGuid();

        Assert.True(await svc.ApproveAsync(requestId, approver));
        Assert.False(await svc.ApproveAsync(requestId, approver));
        Assert.Equal(1, await db.ApprovalSteps.CountAsync());
    }

    [Fact]
    public async Task ApprovedOrRejected_CannotChangeAgain()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);
        var requestId = await svc.CreateApprovalRequestAsync(Guid.NewGuid(), "MM", "PO", "PO-4", "PO-4", 1m, Guid.NewGuid());

        for (int i = 0; i < 3; i++)
            await svc.ApproveAsync(requestId, Guid.NewGuid());

        Assert.False(await svc.ApproveAsync(requestId, Guid.NewGuid()));
    }
}
