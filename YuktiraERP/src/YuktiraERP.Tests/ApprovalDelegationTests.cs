using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ApprovalDelegationTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ActiveDelegation_ResolvesSubstitute_AndModuleSpecificWinsOverGlobal()
    {
        using var db = CreateDb();
        var svc = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var manager = Guid.NewGuid();
        var globalSub = Guid.NewGuid();
        var mmSub = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var g = await svc.CreateAsync(tenant, manager, globalSub, now.AddDays(-1), now.AddDays(5), null, "OOO", "admin");
        Assert.True(g.Success);
        var m = await svc.CreateAsync(tenant, manager, mmSub, now.AddDays(-1), now.AddDays(5), "MM", "MM cover", "admin");
        Assert.True(m.Success);

        Assert.Equal(mmSub, await svc.ResolveEffectiveApproverAsync(tenant, manager, "MM", now));
        Assert.Equal(globalSub, await svc.ResolveEffectiveApproverAsync(tenant, manager, "FI", now));
    }

    [Fact]
    public async Task ExpiredOrFutureDelegation_FallsBackToOriginalApprover()
    {
        using var db = CreateDb();
        var svc = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var manager = Guid.NewGuid();
        var sub = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await svc.CreateAsync(tenant, manager, sub, now.AddDays(-10), now.AddDays(-1), null, "Past", "admin");
        await svc.CreateAsync(tenant, manager, sub, now.AddDays(2), now.AddDays(10), null, "Future", "admin");

        Assert.Equal(manager, await svc.ResolveEffectiveApproverAsync(tenant, manager, "MM", now));
    }

    [Fact]
    public async Task SelfDelegation_AndInvalidDates_AreRejected()
    {
        using var db = CreateDb();
        var svc = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.False((await svc.CreateAsync(tenant, user, user, now, now.AddDays(1), null, "", "admin")).Success);
        Assert.False((await svc.CreateAsync(tenant, user, other, now.AddDays(2), now.AddDays(1), null, "", "admin")).Success);
    }

    [Fact]
    public async Task CircularDelegation_InOverlappingWindow_IsRejected()
    {
        using var db = CreateDb();
        var svc = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.True((await svc.CreateAsync(tenant, alice, bob, now, now.AddDays(5), "MM", "Leave", "alice")).Success);
        var circular = await svc.CreateAsync(tenant, bob, alice, now.AddDays(2), now.AddDays(7), "MM", "Loop", "bob");
        Assert.False(circular.Success);
    }

    [Fact]
    public async Task Revoke_RestoresOriginalApprover_AndIsTenantScoped()
    {
        using var db = CreateDb();
        var svc = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var manager = Guid.NewGuid();
        var sub = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var res = await svc.CreateAsync(tenant, manager, sub, now.AddDays(-1), now.AddDays(5), null, "OOO", "admin");
        Assert.True(res.Success);
        Assert.Equal(manager, await svc.ResolveEffectiveApproverAsync(Guid.NewGuid(), manager, "MM", now));

        Assert.True(await svc.RevokeAsync(tenant, res.Delegation!.Id));
        Assert.Equal(manager, await svc.ResolveEffectiveApproverAsync(tenant, manager, "MM", now));
    }

    [Fact]
    public async Task ApprovalService_GetNextApprover_ResolvesActiveSubstitute()
    {
        using var db = CreateDb();
        var approvals = new ApprovalService(db);
        var delegations = new ApprovalDelegationService(db);
        var tenant = Guid.NewGuid();
        var maker = Guid.NewGuid();
        var manager = Guid.NewGuid();
        var substitute = Guid.NewGuid();
        var admin = Guid.NewGuid();

        var reqId = await approvals.CreateApprovalRequestAsync(tenant, "MM", "PurchaseOrder", "PO-99", "PO-99", 5000m, maker);
        Assert.True(await approvals.AssignApproverAsync(reqId, manager, admin, isAdmin: true));
        Assert.Equal(manager, await approvals.GetNextApproverAsync(reqId));

        var now = DateTime.UtcNow;
        var del = await delegations.CreateAsync(tenant, manager, substitute, now.AddHours(-1), now.AddDays(3), "MM", "OOO", "admin");
        Assert.True(del.Success);

        Assert.Equal(substitute, await approvals.GetNextApproverAsync(reqId));
    }
}
