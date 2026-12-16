using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class StatusManagementServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task AllowedTransition_IsRecorded()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantId);

        var result = await svc.TryTransitionAsync(tenantId, "PurchaseOrder", "PO-1",
            "DRAFT", "PENDING_APPROVAL", "SUBMIT", "alice");

        Assert.True(result.Allowed);
        Assert.False(result.AlreadyApplied);
        var history = await svc.GetHistoryAsync(tenantId, "PurchaseOrder", "PO-1");
        Assert.Single(history);
        Assert.Equal("PENDING_APPROVAL", history[0].ToStatus);
        Assert.Equal("alice", history[0].Actor);
    }

    [Fact]
    public async Task DisallowedTransition_IsRefused_NoLog()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantId);

        var result = await svc.TryTransitionAsync(tenantId, "PurchaseOrder", "PO-2",
            "DRAFT", "RECEIVED", "GR", "alice");

        Assert.False(result.Allowed);
        Assert.Empty(await svc.GetHistoryAsync(tenantId, "PurchaseOrder", "PO-2"));
    }

    [Fact]
    public async Task Chain_UsesLatestStatusAsCurrent()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantId);

        await svc.TryTransitionAsync(tenantId, "PurchaseOrder", "PO-3", "DRAFT", "PENDING_APPROVAL", "SUBMIT", "a");
        await svc.TryTransitionAsync(tenantId, "PurchaseOrder", "PO-3", "PENDING_APPROVAL", "APPROVED", "APPROVE", "b");
        await svc.TryTransitionAsync(tenantId, "PurchaseOrder", "PO-3", "APPROVED", "SENT", "SEND", "b");

        var history = await svc.GetHistoryAsync(tenantId, "PurchaseOrder", "PO-3");
        Assert.Equal(3, history.Count);
        Assert.Equal("SENT", history[^1].ToStatus);
    }

    [Fact]
    public async Task Replay_SameTransition_IsIdempotent()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantId);

        await svc.TryTransitionAsync(tenantId, "InspectionLot", "IL-1", "CREATED", "IN_INSPECTION", "START", "a");
        var replay = await svc.TryTransitionAsync(tenantId, "InspectionLot", "IL-1", "CREATED", "IN_INSPECTION", "START", "a");

        Assert.True(replay.Allowed);
        Assert.True(replay.AlreadyApplied);
        Assert.Single(await svc.GetHistoryAsync(tenantId, "InspectionLot", "IL-1"));
    }

    [Fact]
    public async Task Transitions_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantA);
        await svc.SeedDefaultsAsync(tenantB);

        await svc.TryTransitionAsync(tenantA, "PurchaseOrder", "PO-9", "DRAFT", "PENDING_APPROVAL", "SUBMIT", "a");
        var bHistory = await svc.GetHistoryAsync(tenantB, "PurchaseOrder", "PO-9");
        Assert.Empty(bHistory);
    }

    [Fact]
    public async Task AllowedTransitions_ListedFromRules()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();
        await svc.SeedDefaultsAsync(tenantId);

        var allowed = await svc.GetAllowedTransitionsAsync(tenantId, "JournalEntry", "POSTED");

        Assert.Contains("REVERSED", allowed);
    }

    [Fact]
    public async Task SeedDefaults_IsIdempotent()
    {
        using var db = CreateDb();
        var svc = new StatusManagementService(db);
        var tenantId = Guid.NewGuid();

        await svc.SeedDefaultsAsync(tenantId);
        var count = await db.StatusTransitionRules.CountAsync();
        await svc.SeedDefaultsAsync(tenantId);

        Assert.Equal(count, await db.StatusTransitionRules.CountAsync());
    }
}
