using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DraftServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task SaveAndResume_RoundTripsPayload()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantId = Guid.NewGuid();

        var saved = await svc.SaveDraftAsync(tenantId, "PurchaseOrder", "alice", "PO for MAT-1",
            "{\"vendor\":\"V-1\",\"lines\":[1,2]}");
        var resumed = await svc.GetDraftAsync(tenantId, saved.Id);

        Assert.NotNull(resumed);
        Assert.Equal("PurchaseOrder", resumed!.DocumentType);
        Assert.Contains("V-1", resumed.PayloadJson);
        Assert.Equal("Draft", resumed.Status);
        Assert.Equal(1, resumed.Version);
    }

    [Fact]
    public async Task Resave_BumpsVersion()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantId = Guid.NewGuid();
        var saved = await svc.SaveDraftAsync(tenantId, "PO", "alice", "t", "{}");

        var updated = await svc.SaveDraftAsync(tenantId, "PO", "alice", "t2", "{\"a\":1}", saved.Id);

        Assert.Equal(2, updated.Version);
        Assert.Equal("t2", updated.Title);
    }

    [Fact]
    public async Task OnlyOwner_CanResaveOrDiscard()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantId = Guid.NewGuid();
        var saved = await svc.SaveDraftAsync(tenantId, "PO", "alice", "t", "{}");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            svc.SaveDraftAsync(tenantId, "PO", "bob", "t", "{}", saved.Id));
        Assert.False(await svc.DiscardDraftAsync(tenantId, saved.Id, "bob"));
        Assert.True(await svc.DiscardDraftAsync(tenantId, saved.Id, "alice"));
    }

    [Fact]
    public async Task HandOver_TransfersOwnership()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantId = Guid.NewGuid();
        var saved = await svc.SaveDraftAsync(tenantId, "PO", "alice", "t", "{}");

        var handed = await svc.HandOverAsync(tenantId, saved.Id, "alice", "bob");

        Assert.NotNull(handed);
        Assert.Equal("bob", handed!.OwnerUserId);
        Assert.Equal("HandedOver", handed.Status);
        Assert.Empty(await svc.ListDraftsAsync(tenantId, "alice"));
        Assert.Single(await svc.ListDraftsAsync(tenantId, "bob"));
    }

    [Fact]
    public async Task Expire_MarksOldDrafts()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantId = Guid.NewGuid();
        var saved = await svc.SaveDraftAsync(tenantId, "PO", "alice", "t", "{}");
        var entity = await db.DraftDocuments.SingleAsync();
        entity.ExpiresAtUtc = DateTime.UtcNow.AddDays(-1);
        await db.SaveChangesAsync();

        var expired = await svc.ExpireDraftsAsync(tenantId, DateTime.UtcNow);

        Assert.Equal(1, expired);
        Assert.Equal("Expired", (await svc.GetDraftAsync(tenantId, saved.Id))!.Status);
        Assert.Equal(0, await svc.ExpireDraftsAsync(tenantId, DateTime.UtcNow));
    }

    [Fact]
    public async Task Drafts_AreTenantAndTypeIsolated()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.SaveDraftAsync(tenantA, "PO", "alice", "a", "{}");
        await svc.SaveDraftAsync(tenantA, "SalesOrder", "alice", "b", "{}");
        await svc.SaveDraftAsync(tenantB, "PO", "alice", "c", "{}");

        Assert.Equal(2, (await svc.ListDraftsAsync(tenantA, "alice")).Count);
        Assert.Single(await svc.ListDraftsAsync(tenantA, "alice", "PO"));
        Assert.Single(await svc.ListDraftsAsync(tenantB, "alice"));
    }

    [Fact]
    public async Task SavingDraft_NeverWritesStockOrLedger()
    {
        using var db = CreateDb();
        var svc = new DraftService(db);

        await svc.SaveDraftAsync(Guid.NewGuid(), "PurchaseOrder", "alice", "t", "{\"qty\":10}");

        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Empty(await db.StockBalances.ToListAsync());
        Assert.Empty(await db.UniversalJournals.ToListAsync());
        Assert.Single(await db.DraftDocuments.ToListAsync());
    }
}
