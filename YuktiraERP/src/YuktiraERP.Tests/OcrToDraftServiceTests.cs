using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class OcrToDraftServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static AiDocumentOcrEntity Ocr(Guid tenantId, string data, decimal confidence) => new()
    {
        TenantId = tenantId,
        DocumentType = "PurchaseOrder",
        FileName = "po-scan.pdf",
        ExtractedData = data,
        ConfidenceScore = confidence,
        Status = "Extracted"
    };

    [Fact]
    public async Task CreatesDraft_WithFieldsAndConfidence()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var ocr = Ocr(tenantId, "{\"po_number\":\"PO-1\",\"vendor\":\"ACME\"}", 0.9m);
        db.AiDocumentOcrs.Add(ocr);
        await db.SaveChangesAsync();

        var svc = new OcrToDraftService(db, new DraftService(db));
        var result = await svc.CreateDraftFromOcrAsync(tenantId, "alice", ocr.Id);

        Assert.True(result.Created);
        Assert.Equal("PurchaseOrder", result.DocumentType);
        Assert.Equal(2, result.Fields.Count);
        Assert.All(result.Fields, f => Assert.False(f.NeedsReview));

        var draft = await db.DraftDocuments.SingleAsync();
        Assert.Equal(result.DraftId, draft.Id);
        Assert.Equal("Draft", draft.Status);
        Assert.Contains("PO-1", draft.PayloadJson);
        Assert.Contains("sourceOcrId", draft.PayloadJson);
    }

    [Fact]
    public async Task LowConfidenceField_IsFlaggedForReview()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var ocr = Ocr(tenantId,
            "{\"po_number\":{\"value\":\"PO-1\",\"confidence\":0.95},\"vendor\":{\"value\":\"ACME\",\"confidence\":0.42}}",
            0.9m);
        db.AiDocumentOcrs.Add(ocr);
        await db.SaveChangesAsync();

        var result = await new OcrToDraftService(db, new DraftService(db))
            .CreateDraftFromOcrAsync(tenantId, "alice", ocr.Id);

        var vendor = result.Fields.Single(f => f.Field == "vendor");
        Assert.True(vendor.NeedsReview);
        Assert.Equal(0.42m, vendor.Confidence);
        Assert.False(result.Fields.Single(f => f.Field == "po_number").NeedsReview);
    }

    [Fact]
    public async Task OcrNeverPosts_NoStockOrJournalIsWritten()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var ocr = Ocr(tenantId, "{\"amount\":\"100\"}", 0.99m);
        db.AiDocumentOcrs.Add(ocr);
        await db.SaveChangesAsync();

        await new OcrToDraftService(db, new DraftService(db)).CreateDraftFromOcrAsync(tenantId, "alice", ocr.Id);

        Assert.Empty(await db.UniversalJournals.ToListAsync());
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Empty(await db.StockBalances.ToListAsync());
        Assert.Single(await db.DraftDocuments.ToListAsync());
    }

    [Fact]
    public async Task UnknownOcr_Throws()
    {
        using var db = CreateDb();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OcrToDraftService(db, new DraftService(db)).CreateDraftFromOcrAsync(Guid.NewGuid(), "alice", Guid.NewGuid()));
    }

    [Fact]
    public async Task ForeignTenantOcr_IsNotAccessible()
    {
        using var db = CreateDb();
        var ocr = Ocr(Guid.NewGuid(), "{}", 0.9m);
        db.AiDocumentOcrs.Add(ocr);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OcrToDraftService(db, new DraftService(db)).CreateDraftFromOcrAsync(Guid.NewGuid(), "alice", ocr.Id));
    }
}
