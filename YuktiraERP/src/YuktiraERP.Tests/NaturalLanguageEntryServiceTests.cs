using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class NaturalLanguageEntryServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ParsesPurchaseOrderFields_AndCreatesDraft()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));

        var result = await svc.CreateDraftAsync(Guid.NewGuid(), "alice",
            "create purchase order for MAT-100 qty 5 from ACME at 10.50");

        Assert.Equal("PurchaseOrder", result.DocumentType);
        Assert.Equal("MAT-100", result.Fields["Material"]);
        Assert.Equal("5", result.Fields["Quantity"]);
        Assert.Equal("10.50", result.Fields["UnitPrice"]);
        Assert.Contains("ACME", result.Fields["Vendor"]);
        Assert.Contains("DRAFT ONLY", result.Summary);

        var draft = await db.DraftDocuments.SingleAsync();
        Assert.Equal(result.DraftId, draft.Id);
        Assert.Equal("Draft", draft.Status);
        Assert.Contains("rawText", draft.PayloadJson);
    }

    [Fact]
    public async Task UnrecognizedParts_AreReported_NotGuessed()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));

        var result = await svc.CreateDraftAsync(Guid.NewGuid(), "alice", "make a sales order please");

        Assert.Equal("SalesOrder", result.DocumentType);
        Assert.Empty(result.Fields);
        Assert.Contains("material", result.Unrecognized);
        Assert.Contains("quantity", result.Unrecognized);
        Assert.Contains("Nothing recognized", result.Summary);
    }

    [Fact]
    public async Task NeverPostsToStockOrJournal()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));

        await svc.CreateDraftAsync(Guid.NewGuid(), "alice", "purchase order MAT-1 qty 2 from ACME");

        Assert.Empty(await db.UniversalJournals.ToListAsync());
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Single(await db.DraftDocuments.ToListAsync());
    }

    [Fact]
    public async Task EmptyText_IsRejected()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.CreateDraftAsync(Guid.NewGuid(), "alice", " "));
    }

    [Fact]
    public async Task ArabicKeywords_AreRecognized()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));

        var result = await svc.CreateDraftAsync(Guid.NewGuid(), "alice", "أمر شراء MAT-9 كمية 3");

        Assert.Equal("PurchaseOrder", result.DocumentType);
        Assert.Equal("MAT-9", result.Fields["Material"]);
        Assert.Equal("3", result.Fields["Quantity"]);
    }

    [Fact]
    public async Task Drafts_ArePerUserAndTenant()
    {
        using var db = CreateDb();
        var svc = new NaturalLanguageEntryService(new DraftService(db));
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.CreateDraftAsync(tenantA, "alice", "invoice 1");
        await svc.CreateDraftAsync(tenantB, "bob", "invoice 2");

        var drafts = new DraftService(db);
        Assert.Single(await drafts.ListDraftsAsync(tenantA, "alice"));
        Assert.Empty(await drafts.ListDraftsAsync(tenantA, "bob"));
    }
}
