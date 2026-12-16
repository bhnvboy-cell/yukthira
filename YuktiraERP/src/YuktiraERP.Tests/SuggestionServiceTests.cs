using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class SuggestionServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task GlAccount_IsRankedByFrequency_WithConfidence()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.UniversalJournals.AddRange(
            Journal(tenantId, "WE", "1400"), Journal(tenantId, "WE", "1400"), Journal(tenantId, "WE", "4000"));
        await db.SaveChangesAsync();

        var suggestions = await new SuggestionService(db).SuggestGlAccountAsync(tenantId, "WE");

        Assert.Equal("1400", suggestions[0].Value);
        Assert.Equal(0.6667m, suggestions[0].Confidence);
        Assert.Contains("2/3", suggestions[0].Basis);
        Assert.Equal("4000", suggestions[1].Value);
    }

    [Fact]
    public async Task GlAccount_NoHistory_ReturnsEmpty()
    {
        using var db = CreateDb();
        Assert.Empty(await new SuggestionService(db).SuggestGlAccountAsync(Guid.NewGuid(), "WE"));
    }

    [Fact]
    public async Task Partner_SuggestedFromPurchaseOrderHistory()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.PurchaseOrders.AddRange(
            new PurchaseOrderEntity { TenantId = tenantId, VendorName = "ACME" },
            new PurchaseOrderEntity { TenantId = tenantId, VendorName = "ACME" },
            new PurchaseOrderEntity { TenantId = tenantId, VendorName = "Beta" });
        await db.SaveChangesAsync();

        var suggestions = await new SuggestionService(db).SuggestPartnerAsync(tenantId);

        Assert.Equal("ACME", suggestions[0].Value);
    }

    [Fact]
    public async Task Suggestions_AreTenantIsolated()
    {
        using var db = CreateDb();
        db.UniversalJournals.Add(Journal(Guid.NewGuid(), "WE", "1400"));
        await db.SaveChangesAsync();

        Assert.Empty(await new SuggestionService(db).SuggestGlAccountAsync(Guid.NewGuid(), "WE"));
    }

    [Fact]
    public async Task Decision_IsAudited_ForAcceptAndOverride()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = new SuggestionService(db);

        await svc.LogDecisionAsync(tenantId, "alice", "GoodsReceipt", "GlAccount", "1400", "1400");
        await svc.LogDecisionAsync(tenantId, "alice", "GoodsReceipt", "GlAccount", "1400", "4000");

        var logs = await db.AuditLogs.OrderBy(a => a.CreatedAt).ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l => Assert.Equal("SUGGESTION_DECISION", l.ActionType));
        Assert.Contains("Accepted", logs[0].Description);
        Assert.Contains("Overrode", logs[1].Description);
    }

    [Fact]
    public async Task ReadingSuggestions_WritesNothing()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.UniversalJournals.Add(Journal(tenantId, "WE", "1400"));
        await db.SaveChangesAsync();

        await new SuggestionService(db).SuggestGlAccountAsync(tenantId, "WE");

        Assert.Equal(1, await db.UniversalJournals.CountAsync());
        Assert.Empty(await db.AuditLogs.ToListAsync());
    }

    private static UniversalJournalEntity Journal(Guid tenantId, string docType, string account) => new()
    {
        TenantId = tenantId, DocumentType = docType, AccountCode = account,
        DebitAmount = 10m, PostedAt = DateTime.UtcNow
    };
}
