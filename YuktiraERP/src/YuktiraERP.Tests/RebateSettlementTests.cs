using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class RebateSettlementTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"rebate_settle_{Guid.NewGuid():N}")
            .Options);

    [Fact]
    public async Task SettleRebateAccrual_IsIdempotent_EnforcesCap_AndPostsBalancedLedgerEntries()
    {
        await using var db = CreateDb();
        var tenant = Guid.NewGuid();
        var now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var agreement = new RebateAgreementEntity
        {
            TenantId = tenant,
            AgreementNumber = "REB-2026-01",
            CustomerCode = "CUST-1",
            MaterialGroup = "ALL",
            RebatePercent = 10m,
            ValidFrom = now.AddDays(-10),
            ValidTo = now.AddDays(30),
            Status = "Active"
        };
        db.Set<RebateAgreementEntity>().Add(agreement);
        await db.SaveChangesAsync();

        var sut = new ConditionPricingService(db);
        var inv1 = Guid.NewGuid();

        // First settlement: 10% of 800 = 80, cap = 100
        var first = await sut.SettleRebateAccrualAsync(tenant, new RebateSettlementRequest(
            agreement.Id, inv1, 800m, "SAR", "2026-12", AgreementCap: 100m, AsOf: now));
        Assert.True(first.Success);
        Assert.False(first.Replayed);
        Assert.Equal(80m, first.SettledAmount);
        Assert.NotNull(first.PostedJournalId);

        // Idempotent replay of same invoice returns prior settlement without duplicate journal lines
        var replay = await sut.SettleRebateAccrualAsync(tenant, new RebateSettlementRequest(
            agreement.Id, inv1, 800m, "SAR", "2026-12", AgreementCap: 100m, AsOf: now));
        Assert.True(replay.Success);
        Assert.True(replay.Replayed);
        Assert.Equal(first.AccrualId, replay.AccrualId);
        Assert.Equal(first.PostedJournalId, replay.PostedJournalId);

        // Second invoice: 10% of 500 = 50, capped to remaining 20
        var inv2 = Guid.NewGuid();
        var second = await sut.SettleRebateAccrualAsync(tenant, new RebateSettlementRequest(
            agreement.Id, inv2, 500m, "SAR", "2026-12", AgreementCap: 100m, AsOf: now));
        Assert.True(second.Success);
        Assert.Equal(20m, second.SettledAmount);

        // Third invoice: cap exhausted -> rejected
        var inv3 = Guid.NewGuid();
        var exhausted = await sut.SettleRebateAccrualAsync(tenant, new RebateSettlementRequest(
            agreement.Id, inv3, 500m, "SAR", "2026-12", AgreementCap: 100m, AsOf: now));
        Assert.False(exhausted.Success);
        Assert.Contains("cap", exhausted.Error!, StringComparison.OrdinalIgnoreCase);

        // Balanced GL invariant: sum(Debit) == sum(Credit) == 100
        var postings = await db.LedgerPostings.IgnoreQueryFilters().Where(p => p.TenantId == tenant).ToListAsync();
        Assert.Equal(4, postings.Count);
        Assert.Equal(100m, postings.Sum(p => p.Debit));
        Assert.Equal(100m, postings.Sum(p => p.Credit));
    }
}
