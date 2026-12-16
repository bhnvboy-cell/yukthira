using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase5CommercialTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase5_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task PricingSimulation_AppliesScaleDiscountFreightTaxAndRebate()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.RebateAgreements.Add(new RebateAgreementEntity
        {
            TenantId = tenantId,
            AgreementNumber = "REB-1",
            CustomerCode = "CUST01",
            RebatePercent = 2.5m,
            ValidFrom = DateTime.UtcNow.AddDays(-10),
            ValidTo = DateTime.UtcNow.AddDays(30)
        });
        await db.SaveChangesAsync();

        var svc = new Phase5CommercialService(db);
        var res = await svc.SimulatePricingAsync(tenantId, "CUST01", "MAT01", 100m, 50m, freightPercent: 5m, taxPercent: 10m);

        Assert.Equal(5000m, res.BaseTotal);
        Assert.Equal(250m, res.DiscountAmount); // 5% >= 100 qty
        Assert.Equal(237.50m, res.FreightAmount); // 5% of 4750
        Assert.Equal(498.75m, res.TaxAmount); // 10% of 4987.50
        Assert.Equal(5486.25m, res.NetTotal);
        Assert.Equal(118.75m, res.RebateAccrual); // 2.5% of 4750
        Assert.Equal(5, res.Trace.Count);
    }

    [Fact]
    public async Task AtpAndAllocation_SplitsConfirmedAndBackorder()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-A", Name = "Widget", Stock = 100m });
        db.ProductAllocationRules.Add(new ProductAllocationRuleEntity
        {
            TenantId = tenantId,
            MaterialCode = "MAT-A",
            CustomerGroup = "RETAIL",
            Period = "2026-12",
            AllocatedQty = 40m,
            ConsumedQty = 10m
        });
        await db.SaveChangesAsync();

        var svc = new Phase5CommercialService(db);
        var res = await svc.CheckAtpAndConsumeAllocationAsync(tenantId, "MAT-A", "RETAIL", "2026-12", 50m, consume: true);

        Assert.Equal(30m, res.ConfirmedQty);
        Assert.Equal(20m, res.BackorderQty);
    }

    [Fact]
    public async Task RfxScoringAndVendorEvaluation_AwardBestAndAutoBlockLowScore()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var rfx = new ProcurementRfxEntity
        {
            TenantId = tenantId,
            RfxNumber = "RFX-1",
            Title = "Steel Sheets",
            MaterialCode = "STL-1",
            Quantity = 500m,
            SubmissionDeadline = DateTime.UtcNow.AddDays(5)
        };
        db.ProcurementRfx.Add(rfx);
        db.ProcurementBids.AddRange(
            new ProcurementBidEntity { TenantId = tenantId, RfxId = rfx.Id, VendorCode = "V1", UnitPrice = 100m, LeadTimeDays = 10, QualityRating = 70m },
            new ProcurementBidEntity { TenantId = tenantId, RfxId = rfx.Id, VendorCode = "V2", UnitPrice = 95m, LeadTimeDays = 5, QualityRating = 92m }
        );
        db.Vendors.Add(new VendorEntity { TenantId = tenantId, Code = "V2", Name = "Apex Steel Ltd", TaxId = "TAX-999" });
        await db.SaveChangesAsync();

        var svc = new Phase5CommercialService(db);
        var winner = await svc.ScoreAndAwardRfxAsync(tenantId, rfx.Id);
        Assert.Equal("V2", winner.VendorCode);
        Assert.True(winner.IsAwarded);

        var badEval = await svc.EvaluateSupplierAsync(tenantId, "V1", 40m, 45m, 50m, autoBlockBelow: 50m);
        Assert.True(badEval.IsBlocked);

        var dupes = await svc.FindPotentialDuplicateVendorsAsync(tenantId, "Apex Steel", "TAX-999");
        Assert.Single(dupes);
    }
}
