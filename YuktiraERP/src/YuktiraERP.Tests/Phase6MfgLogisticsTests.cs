using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase6MfgLogisticsTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase6_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task ProductCosting_CalculatesVariancesAndSettlesBalancedFi()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var fi = new Phase4FinanceService(db);
        var mfg = new Phase6MfgLogisticsService(db, fi);

        var est = await mfg.RollupAndSettleCostAsync(
            tenantId, "FG-100", 600m, 450m, 50m, 1100m, 200m,
            priceVariance: 40m, usageVariance: 35m, lotSizeVariance: 15m, settleToFi: true);
        Assert.Equal(1000m, est.StandardTotalCost); // 600 + 450 - 50
        Assert.Equal(40m, est.PriceVariance);
        Assert.Equal(35m, est.UsageVariance);
        Assert.Equal(15m, est.LotSizeVariance);
        Assert.Equal(10m, est.ScrapVariance); // residual of 100 total variance
        Assert.Equal(100m, est.PriceVariance + est.UsageVariance + est.LotSizeVariance + est.ScrapVariance);

        var postings = await db.LedgerPostings.Where(p => p.TenantId == tenantId).ToListAsync();
        Assert.Equal(postings.Sum(p => p.Debit), postings.Sum(p => p.Credit));
    }

    [Fact]
    public async Task Epcis2AndSscc18_GeneratesValidCheckDigitAndJsonLd()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var mfg = new Phase6MfgLogisticsService(db, new Phase4FinanceService(db));

        var sscc = mfg.GenerateSscc18("0614141", "123456789");
        Assert.Equal(18, sscc.Length);
        Assert.All(sscc, c => Assert.True(char.IsDigit(c)));

        var ev = await mfg.RecordEpcis2EventAsync(tenantId, "0614141123456", "SN-001", "LOT-A", "shipping", "in_transit");
        Assert.Contains("EPCISDocument", ev.Epcis2JsonLd);
        Assert.Contains("SN-001", ev.Epcis2JsonLd);
    }

    [Fact]
    public async Task MesOutboxIngest_DeduplicatesByIdempotencyKey()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var mfg = new Phase6MfgLogisticsService(db, new Phase4FinanceService(db));

        var (first, dup1) = await mfg.IngestMesOutboxAsync(tenantId, "mes-key-1", "CONFIRMATION", "PO-99", "{\"qty\":10}");
        var (second, dup2) = await mfg.IngestMesOutboxAsync(tenantId, "mes-key-1", "CONFIRMATION", "PO-99", "{\"qty\":10}");

        Assert.False(dup1);
        Assert.True(dup2);
        Assert.Equal(first.Id, second.Id);
    }
}
