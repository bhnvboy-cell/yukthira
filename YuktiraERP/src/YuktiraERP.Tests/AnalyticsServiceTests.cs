using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class AnalyticsServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static UniversalJournalEntity Line(Guid tenantId, string doc, string account,
        decimal debit, decimal credit, int period = 1, int year = 2026) => new()
    {
        TenantId = tenantId, DocumentNumber = doc, AccountCode = account,
        DebitAmount = debit, CreditAmount = credit, Period = period, FiscalYear = year,
        PostedAt = DateTime.UtcNow
    };

    private static async Task<Guid> SeedAsync(YuktiraDbContext db)
    {
        var tenantId = Guid.NewGuid();
        db.UniversalJournals.AddRange(
            Line(tenantId, "J-1", "1400", 100m, 0m, period: 1),
            Line(tenantId, "J-1", "4000", 0m, 100m, period: 1),
            Line(tenantId, "J-2", "1400", 300m, 0m, period: 2),
            Line(tenantId, "J-2", "4000", 0m, 300m, period: 2),
            Line(tenantId, "J-3", "1010", 50m, 0m, period: 2, year: 2025),
            Line(tenantId, "J-3", "4000", 0m, 50m, period: 2, year: 2025));
        await db.SaveChangesAsync();
        return tenantId;
    }

    [Fact]
    public async Task PeriodTotals_AreGroupedAndYearScoped()
    {
        using var db = CreateDb();
        var tenantId = await SeedAsync(db);

        var periods = await new AnalyticsService(db).GetJournalTotalsByPeriodAsync(tenantId, 2026);

        Assert.Equal(2, periods.Count);
        Assert.Equal(100m, periods[0].Debit);
        Assert.Equal(300m, periods[1].Debit);
        Assert.Equal(400m, periods.Sum(p => p.Credit));
    }

    [Fact]
    public async Task TopAccounts_OrderedByDebit()
    {
        using var db = CreateDb();
        var tenantId = await SeedAsync(db);

        var accounts = await new AnalyticsService(db).GetTopAccountsByDebitAsync(tenantId, top: 2);

        Assert.Equal(2, accounts.Count);
        Assert.Equal("1400", accounts[0].AccountCode);
        Assert.Equal(400m, accounts[0].Debit);
        Assert.Equal(400m, accounts[0].Net);
    }

    [Fact]
    public async Task Summary_CountsLinesAndDocuments_AndChecksBalance()
    {
        using var db = CreateDb();
        var tenantId = await SeedAsync(db);

        var summary = await new AnalyticsService(db).GetSummaryAsync(tenantId);

        Assert.Equal(6, summary.JournalLines);
        Assert.Equal(3, summary.DistinctDocuments);
        Assert.True(summary.IsBalanced); // 500 debit = 500 credit
    }

    [Fact]
    public async Task Summary_FlagsUnbalanced()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.UniversalJournals.Add(Line(tenantId, "J-X", "1400", 10m, 0m));
        await db.SaveChangesAsync();

        Assert.False((await new AnalyticsService(db).GetSummaryAsync(tenantId)).IsBalanced);
    }

    [Fact]
    public async Task Aggregates_AreTenantIsolated()
    {
        using var db = CreateDb();
        await SeedAsync(db);

        var other = await new AnalyticsService(db).GetSummaryAsync(Guid.NewGuid());

        Assert.Equal(0, other.JournalLines);
        Assert.Empty(await new AnalyticsService(db).GetJournalTotalsByPeriodAsync(Guid.NewGuid(), 2026));
    }
}
