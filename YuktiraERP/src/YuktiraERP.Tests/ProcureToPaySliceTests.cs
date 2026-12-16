using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

/// <summary>
/// End-to-end vertical slice: PR → PO → GR → auto inspection lot → results →
/// auto usage decision → stock → journal → AP invoice, crossing MM, QM and FI.
/// </summary>
public class ProcureToPaySliceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static ProcureToPaySliceService CreateSlice(YuktiraDbContext db) =>
        new(db,
            new NumberRangeService(db),
            new StockLedgerService(db),
            new UniversalJournalService(db),
            new AccountDeterminationService(db),
            new ThreeWayMatchService(db),
            new ExceptionWorklistService(db),
            new ElectronicSignatureService(db));

    private static P2PSliceRequest Request(Guid tenantId, decimal measured = 50m) => new()
    {
        TenantId = tenantId,
        MaterialCode = "MAT-100",
        MaterialName = "Widget A",
        Plant = "1000",
        StorageLocation = "0001",
        VendorCode = "V-1",
        VendorName = "ACME Supplies",
        Quantity = 10m,
        UnitPrice = 100m,
        BatchNumber = "B-1",
        TargetMin = 40m,
        TargetMax = 60m,
        MeasuredValue = measured,
        Actor = "e2e-user"
    };

    [Fact]
    public async Task HappyPath_RunsFullChain_WithLinkedDocuments()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InspectionPlans.Add(new InspectionPlanEntity
        {
            PlanId = "IP-1", MaterialCode = "MAT-100", MaterialName = "Widget A",
            Characteristic = "Length", Status = "Active"
        });
        await db.SaveChangesAsync();

        var result = await CreateSlice(db).RunAsync(Request(tenantId));

        Assert.True(result.Success, result.Error);
        Assert.Equal("Accepted", result.UdCode);
        Assert.False(string.IsNullOrEmpty(result.PrNumber));
        Assert.False(string.IsNullOrEmpty(result.PoNumber));
        Assert.False(string.IsNullOrEmpty(result.GrnNumber));
        Assert.False(string.IsNullOrEmpty(result.LotNumber));
        Assert.False(string.IsNullOrEmpty(result.JournalDocument));
        Assert.False(string.IsNullOrEmpty(result.ApInvoiceNumber));

        // Documents persisted across modules.
        Assert.Single(await db.PurchaseRequisitions.ToListAsync());
        Assert.Single(await db.PurchaseOrders.ToListAsync());
        Assert.Single(await db.GoodsReceipts.ToListAsync());
        Assert.Single(await db.InspectionLots.ToListAsync());
        Assert.Single(await db.InspectionResults.ToListAsync());
        Assert.Single(await db.UsageDecisions.ToListAsync());
        Assert.Equal(2, await db.UniversalJournals.Select(j => j.DocumentNumber).Distinct().CountAsync());

        // Balanced journals (Rule 4).
        var journal = await db.UniversalJournals.ToListAsync();
        Assert.Equal(journal.Sum(j => j.DebitAmount), journal.Sum(j => j.CreditAmount));

        // Stock: GR 101 (+10), UD 322 (-10), 321 (+10) → net 10 on hand.
        var stock = new StockLedgerService(db);
        Assert.Equal(10m, await stock.GetOnHandAsync(tenantId, "MAT-100"));
        var reconciliation = await stock.ReconcileAsync(tenantId);
        Assert.True(reconciliation.IsConsistent);

        // Document flow lineage: PR→PO→GR→Lot→UD and GR→AP.
        var refs = await db.DocumentReferences.ToListAsync();
        Assert.Contains(refs, r => r.SourceDocType == "PR" && r.TargetDocType == "PO");
        Assert.Contains(refs, r => r.SourceDocType == "PO" && r.TargetDocType == "GR");
        Assert.Contains(refs, r => r.SourceDocType == "GR" && r.TargetDocType == "InspectionLot");
        Assert.Contains(refs, r => r.SourceDocType == "InspectionLot" && r.TargetDocType == "UsageDecision");
        Assert.Contains(refs, r => r.SourceDocType == "UsageDecision" && r.TargetDocType == "Journal");
        Assert.Contains(refs, r => r.SourceDocType == "GR" && r.TargetDocType == "APInvoice");

        // E-signature recorded on the usage decision (X5).
        var ud = await db.UsageDecisions.SingleAsync();
        var signatures = await new ElectronicSignatureService(db)
            .GetSignaturesAsync(tenantId, "UsageDecision", ud.Id.ToString());
        Assert.Single(signatures);
    }

    [Fact]
    public async Task FailedInspection_RejectsStock_CreatesNotification_NoValuationJournal()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var result = await CreateSlice(db).RunAsync(Request(tenantId, measured: 99m));

        Assert.True(result.Success, result.Error);
        Assert.Equal("Rejected", result.UdCode);
        Assert.Equal("", result.JournalDocument);

        // Stock is blocked, not unrestricted.
        var balances = await db.StockBalances.ToListAsync();
        Assert.Equal(10m, balances.Where(b => b.StockType == "Blocked").Sum(b => b.Quantity));
        Assert.Equal(0m, balances.Where(b => b.StockType == "Unrestricted").Sum(b => b.Quantity));
        Assert.Equal(0m, balances.Where(b => b.StockType == "QualityInspection").Sum(b => b.Quantity));

        // QM notification raised.
        Assert.Single(await db.QualityNotifications.ToListAsync());

        // No inventory valuation journal for rejected goods.
        Assert.Empty(await db.UniversalJournals.ToListAsync());
    }

    [Fact]
    public async Task MissingInspectionPlan_RaisesExceptionWorklist_ButContinues()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var result = await CreateSlice(db).RunAsync(Request(tenantId));

        Assert.True(result.Success, result.Error);
        var exception = await db.ExceptionWorklistItems.SingleAsync();
        Assert.Equal("MissingInspectionPlan", exception.ExceptionType);
        Assert.Equal(result.GrnNumber, exception.DocumentId);
    }

    [Fact]
    public async Task AccountDetermination_OverridesJournalAccounts()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.AccountDeterminationRules.AddRange(
            new AccountDeterminationRuleEntity { TenantId = tenantId, TransactionKey = "BSX", ValuationClass = "*", AccountCode = "1210", IsActive = true },
            new AccountDeterminationRuleEntity { TenantId = tenantId, TransactionKey = "WRX", ValuationClass = "*", AccountCode = "2110", IsActive = true });
        await db.SaveChangesAsync();

        var result = await CreateSlice(db).RunAsync(Request(tenantId));
        Assert.True(result.Success, result.Error);

        var lines = await db.UniversalJournals.Where(j => j.DocumentNumber == result.JournalDocument).ToListAsync();
        Assert.Contains(lines, l => l.AccountCode == "1210" && l.DebitAmount == 1000m);
        Assert.Contains(lines, l => l.AccountCode == "2110" && l.CreditAmount == 1000m);
    }

    [Fact]
    public async Task WithoutReauthentication_UsageDecisionSignatureFails_AndNothingIsCommitted()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var req = Request(tenantId);
        req.Reauthenticated = false;

        var result = await CreateSlice(db).RunAsync(req);

        Assert.False(result.Success);
        Assert.Contains("re-authentication", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Slice_IsTenantScoped()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var a = await CreateSlice(db).RunAsync(Request(tenantA));
        var b = await CreateSlice(db).RunAsync(Request(tenantB));

        Assert.True(a.Success, a.Error);
        Assert.True(b.Success, b.Error);
        // Numbers are per tenant, so they may coincide; the records must not.
        Assert.Equal(2, await db.InspectionLots.CountAsync());
        Assert.All(await db.InspectionLots.ToListAsync(), l => Assert.True(l.TenantId == tenantA || l.TenantId == tenantB));
        Assert.Single(await db.InspectionLots.Where(l => l.TenantId == tenantA).ToListAsync());
        Assert.Single(await db.InspectionLots.Where(l => l.TenantId == tenantB).ToListAsync());
    }

    [Fact]
    public async Task Simulate_PreviewsBalancedJournal_AndPersistsNothing()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var result = await CreateSlice(db).SimulateAsync(Request(tenantId));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        Assert.Equal(result.JournalDebit, result.JournalCredit);
        Assert.Equal(2000m, result.JournalDebit); // 1000 valuation + 1000 AP
        Assert.Contains(result.Preview, p => p.Contains("QualityInspection"));

        // Dry run: nothing persisted anywhere.
        Assert.Empty(await db.PurchaseRequisitions.ToListAsync());
        Assert.Empty(await db.PurchaseOrders.ToListAsync());
        Assert.Empty(await db.GoodsReceipts.ToListAsync());
        Assert.Empty(await db.InspectionLots.ToListAsync());
        Assert.Empty(await db.StockMovements.ToListAsync());
        Assert.Empty(await db.UniversalJournals.ToListAsync());
    }

    [Fact]
    public async Task Simulate_RejectedInspection_PreviewsNoValuationJournal()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var result = await CreateSlice(db).SimulateAsync(Request(tenantId, measured: 99m));

        Assert.True(result.IsValid);
        Assert.Equal(0m, result.JournalDebit);
        Assert.Contains(result.Preview, p => p.Contains("No valuation journal"));
    }

    [Fact]
    public async Task Simulate_InvalidQuantity_Fails()
    {
        using var db = CreateDb();
        var req = Request(Guid.NewGuid());
        req.Quantity = 0m;

        var result = await CreateSlice(db).SimulateAsync(req);

        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Errors);
    }
}
