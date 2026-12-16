using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

/// <summary>Inspection lot exclusive lock semantics (the rules the lot pages and API rely on).</summary>
public class InspectionLotLockTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task SecondUser_CannotLockLot_WhileFirstWorks()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenant = Guid.NewGuid();
        Assert.True((await svc.TryAcquireAsync(tenant, "InspectionLot", "L1", "alice")).Acquired);
        var r = await svc.TryAcquireAsync(tenant, "InspectionLot", "L1", "bob");
        Assert.False(r.Acquired);
        Assert.Equal("alice", r.LockedBy);
    }

    [Fact]
    public async Task Owner_Release_AllowsOtherUser()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenant = Guid.NewGuid();
        await svc.TryAcquireAsync(tenant, "InspectionLot", "L1", "alice");
        Assert.True(await svc.ReleaseAsync(tenant, "InspectionLot", "L1", "alice"));
        Assert.True((await svc.TryAcquireAsync(tenant, "InspectionLot", "L1", "bob")).Acquired);
    }

    [Fact]
    public async Task NonOwner_CannotRelease_WithoutForce()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        var tenant = Guid.NewGuid();
        await svc.TryAcquireAsync(tenant, "InspectionLot", "L1", "alice");
        Assert.False(await svc.ReleaseAsync(tenant, "InspectionLot", "L1", "bob"));
        Assert.NotNull(await svc.GetLockAsync(tenant, "InspectionLot", "L1"));
    }

    [Fact]
    public async Task Locks_AreTenantScoped()
    {
        using var db = CreateDb();
        var svc = new DocumentLockService(db);
        await svc.TryAcquireAsync(Guid.NewGuid(), "InspectionLot", "L1", "alice");
        Assert.True((await svc.TryAcquireAsync(Guid.NewGuid(), "InspectionLot", "L1", "bob")).Acquired);
    }
}
