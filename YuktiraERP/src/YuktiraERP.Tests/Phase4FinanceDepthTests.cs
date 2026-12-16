using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase4FinanceDepthTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase4_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task DoubleEntryInvariant_PropertyTestAcross50RandomMultiLedgerPostingsAndReversals()
    {
        using var db = CreateInMemoryDb();
        var svc = new Phase4FinanceService(db);
        var tenantId = Guid.NewGuid();
        var rng = new Random(20261209);
        var ledgers = new[] { "0L", "2L", "TL" };

        for (int trial = 0; trial < 50; trial++)
        {
            var ledger = ledgers[trial % ledgers.Length];
            var amount = Math.Round((decimal)(rng.NextDouble() * 10000 + 1), 2);
            var split = Math.Round(amount * 0.4m, 2);
            var rem = amount - split;

            var docNo = $"DOC-{trial:D4}";
            var lines = new List<LedgerLineInput>
            {
                new("1010", amount, 0m, "Cash/AR"),
                new("4000", 0m, split, "Revenue A"),
                new("2200", 0m, rem, "Tax Payable")
            };

            var posted = await svc.PostBalancedEntryAsync(tenantId, ledger, docNo, DateTime.UtcNow, lines);
            Assert.Equal(posted.Sum(p => p.Debit), posted.Sum(p => p.Credit));

            if (trial % 5 == 0)
            {
                var rev = await svc.ReverseDocumentAsync(tenantId, ledger, docNo, DateTime.UtcNow);
                Assert.Equal(rev.Sum(p => p.Debit), rev.Sum(p => p.Credit));
            }
        }

        // Global ledger invariant check across every ledger
        foreach (var ledger in ledgers)
        {
            var all = await db.LedgerPostings.Where(p => p.TenantId == tenantId && p.LedgerCode == ledger).ToListAsync();
            Assert.Equal(all.Sum(p => p.Debit), all.Sum(p => p.Credit));
        }

        // Unbalanced entry must throw
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.PostBalancedEntryAsync(tenantId, "0L", "BAD-1", DateTime.UtcNow, new[]
            {
                new LedgerLineInput("1010", 100m, 0m),
                new LedgerLineInput("4000", 0m, 99.99m)
            }));
    }

    [Fact]
    public async Task BankStatementImport_Mt940AndCamt053_AutoMatchesOpenAr()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.AREntries.Add(new AREntryEntity
        {
            TenantId = tenantId,
            DocumentNumber = "INV-1001",
            Date = DateTime.UtcNow,
            CustomerName = "Acme Corp",
            Amount = 1500m,
            ReceivedAmount = 0m,
            Status = "Open"
        });
        await db.SaveChangesAsync();

        var svc = new Phase4FinanceService(db);
        var mt940 = ":60F:C260101EUR0,00\n:61:260115C1500,00NTRFINV-1001";
        var imp1 = await svc.ImportAndAutoMatchBankStatementAsync(tenantId, "MT940", "DE89001", "STMT-1", mt940);
        Assert.Equal(1, imp1.LineCount);
        Assert.Equal(1, imp1.MatchedCount);

        var camt = @"<Document><BkToCstmrStmt><Stmt><Ntry><Amt Ccy=""EUR"">1500.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><BookgDt><Dt>2026-01-15</Dt></BookgDt><NtryDtls><TxDtls><Refs><EndToEndId>INV-1001</EndToEndId></Refs></TxDtls></NtryDtls></Ntry></Stmt></BkToCstmrStmt></Document>";
        var imp2 = await svc.ImportAndAutoMatchBankStatementAsync(tenantId, "CAMT053", "DE89001", "STMT-2", camt);
        Assert.Equal(1, imp2.LineCount);
        Assert.Equal(1, imp2.MatchedCount);
    }

    [Fact]
    public async Task Ifrs15AndIfrs16_AllocateAndPostBalancedJournals()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var svc = new Phase4FinanceService(db);

        var contract = await svc.CreateRevenueContractAsync(
            tenantId, "RC-1", "Global Tech", 9000m, DateTime.UtcNow, DateTime.UtcNow.AddYears(1),
            new[] { ("License", 8000m, "PointInTime"), ("Support", 2000m, "OverTime") });

        var obs = await db.RevenueObligations.Where(o => o.ContractId == contract.Id).ToListAsync();
        Assert.Equal(9000m, obs.Sum(o => o.AllocatedPrice));

        var lease = await svc.CreateLeaseContractAsync(tenantId, "L-100", "PropCo", "Warehouse", DateTime.UtcNow, 12, 1000m, 0.06m);
        Assert.True(lease.InitialRouAsset > 11000m && lease.InitialRouAsset < 12000m);

        var monthRes = await svc.RunMonthlyLeaseScheduleAsync(tenantId, lease.Id);
        Assert.True(monthRes.InterestExpense > 0);
        Assert.True(monthRes.EndingLiability < lease.InitialRouAsset);

        var postings = await db.LedgerPostings.Where(p => p.TenantId == tenantId).ToListAsync();
        Assert.Equal(postings.Sum(p => p.Debit), postings.Sum(p => p.Credit));
    }

    [Fact]
    public async Task CloseCockpit_EnforcesTaskDependencies()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var t1 = new CloseCockpitTaskEntity { TenantId = tenantId, FiscalPeriod = "2026-12", TaskCode = "T1", TaskName = "AP Subledger Close" };
        var t2 = new CloseCockpitTaskEntity { TenantId = tenantId, FiscalPeriod = "2026-12", TaskCode = "T2", TaskName = "FX Revaluation", DependsOnTaskCode = "T1" };
        db.CloseCockpitTasks.AddRange(t1, t2);
        await db.SaveChangesAsync();

        var svc = new Phase4FinanceService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteCloseTaskAsync(tenantId, t2.Id, "controller"));

        await svc.ExecuteCloseTaskAsync(tenantId, t1.Id, "controller");
        var done2 = await svc.ExecuteCloseTaskAsync(tenantId, t2.Id, "controller");
        Assert.Equal("Completed", done2.Status);
    }
}
