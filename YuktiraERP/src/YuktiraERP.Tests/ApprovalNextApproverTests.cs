using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ApprovalNextApproverTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<(ApprovalService Svc, Guid RequestId, Guid Maker)> CreateRequestAsync(YuktiraDbContext db)
    {
        var svc = new ApprovalService(db);
        var maker = Guid.NewGuid();
        var id = await svc.CreateApprovalRequestAsync(Guid.NewGuid(), "MM", "PurchaseOrder", "PO-1", "PO-1", 1000m, maker);
        return (svc, id, maker);
    }

    [Fact]
    public async Task NoAssignment_NextApproverIsNull()
    {
        using var db = CreateDb();
        var (svc, requestId, _) = await CreateRequestAsync(db);

        Assert.Null(await svc.GetNextApproverAsync(requestId));
    }

    [Fact]
    public async Task AdminAssigns_NextApproverIsVisible()
    {
        using var db = CreateDb();
        var (svc, requestId, _) = await CreateRequestAsync(db);
        var approver = Guid.NewGuid();

        Assert.True(await svc.AssignApproverAsync(requestId, approver, Guid.NewGuid(), isAdmin: true));
        Assert.Equal(approver, await svc.GetNextApproverAsync(requestId));
    }

    [Fact]
    public async Task NonAdmin_CannotAssign()
    {
        using var db = CreateDb();
        var (svc, requestId, _) = await CreateRequestAsync(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            svc.AssignApproverAsync(requestId, Guid.NewGuid(), Guid.NewGuid(), isAdmin: false));
        Assert.Null(await svc.GetNextApproverAsync(requestId));
    }

    [Fact]
    public async Task AssignTwice_DoesNotOverwrite()
    {
        using var db = CreateDb();
        var (svc, requestId, _) = await CreateRequestAsync(db);
        var first = Guid.NewGuid();

        Assert.True(await svc.AssignApproverAsync(requestId, first, Guid.NewGuid(), isAdmin: true));
        Assert.False(await svc.AssignApproverAsync(requestId, Guid.NewGuid(), Guid.NewGuid(), isAdmin: true));
        Assert.Equal(first, await svc.GetNextApproverAsync(requestId));
    }

    [Fact]
    public async Task UnknownRequest_ReturnsNullAndDoesNotAssign()
    {
        using var db = CreateDb();
        var svc = new ApprovalService(db);

        Assert.Null(await svc.GetNextApproverAsync(Guid.NewGuid()));
        Assert.False(await svc.AssignApproverAsync(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), isAdmin: true));
    }

    [Fact]
    public async Task ApprovedRequest_HasNoNextApprover()
    {
        using var db = CreateDb();
        var (svc, requestId, maker) = await CreateRequestAsync(db);
        for (var i = 0; i < 3; i++)
            Assert.True(await svc.ApproveAsync(requestId, Guid.NewGuid()));

        var request = await db.ApprovalRequests.FindAsync(requestId);
        Assert.Equal("Approved", request!.Status);
        Assert.Null(await svc.GetNextApproverAsync(requestId));
    }
}
