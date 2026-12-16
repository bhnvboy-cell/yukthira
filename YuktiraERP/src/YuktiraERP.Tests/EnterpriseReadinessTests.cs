using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class EnterpriseReadinessTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"wave1_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static PriceContext Ctx(decimal qty = 100m, string? basePrice = null) => new(
        MaterialCode: "MAT01",
        MaterialGroup: "MG1",
        CustomerCode: "CUST01",
        CustomerGroup: "RETAIL",
        SalesOrg: "SA01",
        DistributionChannel: "01",
        Plant: "P100",
        Quantity: qty,
        Uom: "EA",
        Currency: "USD",
        BaseUnitPrice: basePrice == null ? null : decimal.Parse(basePrice));

    private static async Task<(ConditionTypeEntity pr00, ConditionTypeEntity k007)> SeedPricingAsync(
        YuktiraDbContext db, Guid tenantId)
    {
        var pr00 = new ConditionTypeEntity { TenantId = tenantId, Code = "PR00", CalculationType = "AMOUNT", Polarity = "ADDITIVE" };
        var k007 = new ConditionTypeEntity { TenantId = tenantId, Code = "K007", CalculationType = "PERCENT", Polarity = "SUBTRACTIVE" };
        db.ConditionTypes.AddRange(pr00, k007);
        var seq = new AccessSequenceEntity { TenantId = tenantId, Code = "Z001", Priority = 10, Active = true };
        db.AccessSequences.Add(seq);
        db.AccessSteps.AddRange(
            new AccessStepEntity { TenantId = tenantId, SequenceId = seq.Id, StepNo = 10, ConditionTypeCode = "PR00" },
            new AccessStepEntity { TenantId = tenantId, SequenceId = seq.Id, StepNo = 20, ConditionTypeCode = "K007" });
        await db.SaveChangesAsync();
        return (pr00, k007);
    }

    [Fact]
    public async Task Pricing_AppliesSequenceSpecificityScaleAndRebate()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        await SeedPricingAsync(db, tenantId);

        var now = DateTime.UtcNow;
        var baseRecord = new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "PR00", SequenceCode = "Z001",
            ValidFrom = now.AddDays(-10), ValidTo = now.AddDays(10), Amount = 50m, Currency = "USD", Uom = "EA"
        };
        var generic = new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "K007", SequenceCode = "Z001",
            CustomerCode = "*", ValidFrom = now.AddDays(-10), ValidTo = now.AddDays(10),
            PercentageValue = 15m, Currency = "USD", Uom = "EA"
        };
        var specific = new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "K007", SequenceCode = "Z001",
            CustomerCode = "CUST01", ValidFrom = now.AddDays(-10), ValidTo = now.AddDays(10),
            PercentageValue = 5m, Currency = "USD", Uom = "EA"
        };
        db.ConditionRecords.AddRange(baseRecord, generic, specific);
        db.ConditionScales.Add(new ConditionScaleEntity
        {
            TenantId = tenantId, RecordId = generic.Id, FromQuantity = 50m, Rate = 15m
        });
        db.Set<RebateAgreementEntity>().Add(new RebateAgreementEntity
        {
            TenantId = tenantId, AgreementNumber = "R1", CustomerCode = "CUST01",
            RebatePercent = 2m, ValidFrom = now.AddDays(-10), ValidTo = now.AddDays(10)
        });
        await db.SaveChangesAsync();

        var svc = new ConditionPricingService(db);
        var result = await svc.SimulateAsync(tenantId, Ctx(), now, idempotencyKey: "sim-1");

        Assert.True(result.Success);
        Assert.Equal(5000m, result.BaseAmount);   // PR00 amount 50 * 100
        Assert.Equal(4750m, result.NetAmount);    // specific 5% wins over generic 15%
        Assert.Equal(95m, result.RebateAccrual);  // 2% of 4750
        Assert.Equal(2, result.Trace.Count);
        Assert.Equal("K007", result.Trace[1].ConditionType);
        Assert.Equal(5m, result.Trace[1].Rate);

        // Idempotent replay returns the same persisted trace.
        var replay = await svc.SimulateAsync(tenantId, Ctx(), now, idempotencyKey: "sim-1");
        Assert.Equal(2, replay.Trace.Count);
        Assert.Equal(4750m, replay.NetAmount);
    }

    [Fact]
    public async Task Pricing_ReportsTaxSeparatelyFromNet()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        await SeedPricingAsync(db, tenantId);
        var now = DateTime.UtcNow;

        db.ConditionTypes.Add(new ConditionTypeEntity
        {
            TenantId = tenantId, Code = "MWST", CalculationType = "PERCENT",
            Polarity = "ADDITIVE", AccountKey = "MWS"
        });
        await db.SaveChangesAsync();

        var seq = await db.AccessSequences.SingleAsync(s => s.TenantId == tenantId && s.Code == "Z001");
        db.AccessSteps.Add(new AccessStepEntity
        {
            TenantId = tenantId, SequenceId = seq.Id, StepNo = 40, ConditionTypeCode = "MWST"
        });
        db.ConditionRecords.AddRange(
            new ConditionRecordEntity
            {
                TenantId = tenantId, ConditionTypeCode = "PR00", SequenceCode = "Z001",
                ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), Amount = 50m, Currency = "USD", Uom = "EA"
            },
            new ConditionRecordEntity
            {
                TenantId = tenantId, ConditionTypeCode = "K007", SequenceCode = "Z001", CustomerCode = "CUST01",
                ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), PercentageValue = 5m, Currency = "USD", Uom = "EA"
            },
            new ConditionRecordEntity
            {
                TenantId = tenantId, ConditionTypeCode = "MWST", SequenceCode = "Z001",
                ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), PercentageValue = 15m, Currency = "USD", Uom = "EA"
            });
        await db.SaveChangesAsync();

        var svc = new ConditionPricingService(db);
        var result = await svc.SimulateAsync(tenantId, Ctx(), now, idempotencyKey: "tax-1");

        Assert.True(result.Success);
        Assert.Equal(4750m, result.NetAmount);
        Assert.Equal(712.5m, result.TaxAmount); // 15% of net, stored separately
        Assert.Equal(3, result.Trace.Count);
        var taxStep = result.Trace.Single(t => t.ConditionType == "MWST");
        Assert.Equal(taxStep.BeforeAmount, taxStep.AfterAmount);

        var replay = await svc.SimulateAsync(tenantId, Ctx(), now, idempotencyKey: "tax-1");
        Assert.Equal(4750m, replay.NetAmount);
        Assert.Equal(712.5m, replay.TaxAmount);
    }

    [Fact]
    public async Task Pricing_RejectsCurrencyWithoutConversion()    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        await SeedPricingAsync(db, tenantId);
        var now = DateTime.UtcNow;
        db.ConditionRecords.Add(new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "PR00", SequenceCode = "Z001",
            ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), Amount = 50m,
            Currency = "EUR", Uom = "EA"
        });
        await db.SaveChangesAsync();

        var svc = new ConditionPricingService(db);
        var result = await svc.SimulateAsync(tenantId, Ctx(), now);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("conversion", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Pricing_ValidityBoundaryIsInclusive()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        await SeedPricingAsync(db, tenantId);
        var now = DateTime.UtcNow;
        db.ConditionRecords.Add(new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "PR00", SequenceCode = "Z001",
            ValidFrom = now.AddDays(-5), ValidTo = now, Amount = 10m, Currency = "USD", Uom = "EA"
        });
        await db.SaveChangesAsync();

        var svc = new ConditionPricingService(db);
        var result = await svc.SimulateAsync(tenantId, Ctx(qty: 2m), now);

        Assert.True(result.Success);
        Assert.Equal(20m, result.NetAmount);
    }

    [Fact]
    public async Task Costing_RollsUpMaterialConversionAndSettlesIdempotently()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "RAW2", Name = "Bolt", Price = 8m });
        db.CostActivityRates.Add(new CostActivityRateEntity
        {
            TenantId = tenantId, Plant = "P100", CostCenter = "CC1", ActivityType = "LAB",
            Currency = "USD", RatePerUnit = 30m, ValidFrom = DateTime.UtcNow.AddDays(-10), ValidTo = DateTime.UtcNow.AddDays(10)
        });
        await db.SaveChangesAsync();

        var svc = new CostingCloseService(db);
        var rollup = await svc.RollUpAsync(tenantId, new CostRollupRequest(
            MaterialCode: "FG",
            Plant: "P100",
            Currency: "USD",
            LotSize: 10m,
            Components: new[]
            {
                new BomComponentInput("RAW1", QuantityPer: 2m, UnitCost: 10m, ScrapPercent: 10m),
                new BomComponentInput("RAW2", QuantityPer: 1m, UnitCost: 0m)
            },
            Operations: new[]
            {
                new RoutingOperationInput("OP1", "WC1", "CC1", "LAB", Hours: 5m, RatePerUnit: 20m),
                new RoutingOperationInput("OP2", "WC1", "CC1", "LAB", Hours: 2m)
            }));

        Assert.True(rollup.Success);
        Assert.Equal(300m, rollup.MaterialCost);    // (2*10*1.1*10) + (1*10*8)
        Assert.Equal(160m, rollup.ConversionCost);  // 5*20 + 2*30
        Assert.Equal(460m, rollup.StandardTotal);

        var settle1 = await svc.SettleAsync(tenantId, new CostSettlementRequest(
            "PO-1", "2026-12", "0L", StandardAmount: 1000m, ActualAmount: 1150m,
            GoodQty: 10m, ScrapQty: 1m, IdempotencyKey: "settle-1"));
        var settle2 = await svc.SettleAsync(tenantId, new CostSettlementRequest(
            "PO-1", "2026-12", "0L", StandardAmount: 1000m, ActualAmount: 1150m,
            GoodQty: 10m, ScrapQty: 1m, IdempotencyKey: "settle-1"));

        Assert.True(settle1.Success);
        Assert.Equal(150m, settle1.VarianceAmount);
        Assert.Equal(settle1.SettlementId, settle2.SettlementId);
        Assert.Equal(1, await db.CostSettlements.CountAsync());
        Assert.Equal(2, await db.LedgerPostings.CountAsync());
        var wip = await db.WipBalances.SingleAsync();
        Assert.Equal(150m, wip.ClosingBalance);
    }

    [Fact]
    public async Task Costing_DetectsBomCycle()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var svc = new CostingCloseService(db);

        var result = await svc.RollUpAsync(tenantId, new CostRollupRequest(
            "A", "P100", "USD", 1m,
            new[]
            {
                new BomComponentInput("B", 1m, 5m, ParentMaterial: "A"),
                new BomComponentInput("A", 1m, 5m, ParentMaterial: "B")
            },
            Array.Empty<RoutingOperationInput>()));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("cycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Payroll_KsaRulesRunIsIdempotentAndGeneratesWps()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var svc = new PayrollRuleSetService(db);
        var now = DateTime.UtcNow;

        await svc.RegisterRuleSetAsync(tenantId, new RegisterRuleSetRequest(
            "SAU", "T1", now.AddYears(-1), now.AddYears(1), "test",
            "{\"currency\":\"SAR\",\"gosiEmployeeRate\":0.0975,\"gosiEmployerRate\":0.1175,\"gosiExpatEmployerRate\":0.02,\"gosiCap\":45000}"));

        var request = new PayrollRunRequest("SAU", "2026-12", now, "T1", new[]
        {
            new EmployeePayrollInput("E1", BasicPay: 8000m, Allowances: 2000m, IsCitizen: true)
        });

        var run = await svc.RunPayrollAsync(tenantId, request);
        Assert.True(run.Success);
        Assert.Equal(4, run.Lines.Count);
        Assert.Contains(run.Lines, l => l.LineCode == "GOSI_EE" && l.Amount == 975m);
        Assert.Contains(run.Lines, l => l.LineCode == "GOSI_ER" && l.Amount == 1175m);
        Assert.Contains(run.Lines, l => l.LineCode == "NET" && l.Amount == 9025m);

        var replay = await svc.RunPayrollAsync(tenantId, request);
        Assert.Equal(run.RunId, replay.RunId);
        Assert.Equal(1, await db.PayrollRuns.CountAsync());

        var wps = await svc.GenerateWpsBatchAsync(tenantId, run.RunId!.Value, "SIF");
        Assert.True(wps.Success);
        Assert.Equal(1, wps.RecordCount);
        Assert.Contains("EDR_HEADER", wps.BankFile);
        Assert.False(string.IsNullOrWhiteSpace(wps.FileHash));
    }

    [Fact]
    public async Task Payroll_ExpatEmployerRateAndUnsupportedCountry()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var svc = new PayrollRuleSetService(db);
        var now = DateTime.UtcNow;
        await svc.RegisterRuleSetAsync(tenantId, new RegisterRuleSetRequest(
            "SAU", "T1", now.AddYears(-1), now.AddYears(1), "test",
            "{\"currency\":\"SAR\",\"gosiEmployeeRate\":0.0975,\"gosiEmployerRate\":0.1175,\"gosiExpatEmployerRate\":0.02,\"gosiCap\":45000}"));

        var run = await svc.RunPayrollAsync(tenantId, new PayrollRunRequest("SAU", "2026-12", now, null, new[]
        {
            new EmployeePayrollInput("X1", 5000m, 0m, IsCitizen: false)
        }));
        Assert.True(run.Success);
        Assert.DoesNotContain(run.Lines, l => l.LineCode == "GOSI_EE");
        Assert.Contains(run.Lines, l => l.LineCode == "GOSI_ER" && l.Amount == 100m);

        var unsupported = await svc.RunPayrollAsync(tenantId, new PayrollRunRequest("XXX", "2026-12", now, null, new[]
        {
            new EmployeePayrollInput("Z1", 1000m, 0m)
        }));
        Assert.False(unsupported.Success);
        Assert.Contains("rule set", unsupported.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Payroll_EosbTerminationEntitlement()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var svc = new PayrollRuleSetService(db);

        var result = await svc.CalculateEosbAsync(tenantId, new EosbRequest(
            "E1", new DateTime(2019, 1, 1), new DateTime(2025, 1, 1), 10000m, "SAR", "TERMINATION"));

        Assert.True(result.Success);
        Assert.Equal(35000m, result.AccrualAmount); // 2.5 + 1.0 months * 10000
    }

    [Fact]
    public async Task Identity_DenyByDefaultOrgScopePolicyAndMasking()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        db.RolePermissionEntities.Add(new RolePermissionEntity
        {
            TenantId = tenantId, Role = "CLERK", PermissionKey = "invoice.read", Effect = "ALLOW"
        });
        db.OrgAssignments.Add(new OrgAssignmentEntity
        {
            TenantId = tenantId, UserId = userId, Dimension = "company", Value = "1000"
        });
        db.PolicyRules.Add(new PolicyRuleEntity
        {
            TenantId = tenantId, PermissionKey = "invoice.read", Effect = "Deny",
            Priority = 10, ConditionJson = "{\"plant\":\"P2\"}"
        });
        db.FieldPolicies.AddRange(
            new FieldPolicyEntity { TenantId = tenantId, FieldName = "nationalId", Purpose = "*", Effect = "MASK" },
            new FieldPolicyEntity { TenantId = tenantId, FieldName = "salary", Purpose = "analytics", Effect = "OMIT" });
        await db.SaveChangesAsync();

        var svc = new EnterpriseIdentityService(db);
        var clerk = new Actor(tenantId, userId, "clerk", new[] { "CLERK" });

        var allowed = await svc.AuthorizeAsync(clerk, "invoice.read", new ResourceScope(CompanyCode: "1000", Plant: "P1"));
        Assert.True(allowed.Allowed);

        var wrongCompany = await svc.AuthorizeAsync(clerk, "invoice.read", new ResourceScope(CompanyCode: "2000", Plant: "P1"));
        Assert.False(wrongCompany.Allowed);

        var deniedPlant = await svc.AuthorizeAsync(clerk, "invoice.read", new ResourceScope(CompanyCode: "1000", Plant: "P2"));
        Assert.False(deniedPlant.Allowed);

        var unknownPerm = await svc.AuthorizeAsync(clerk, "payroll.run", new ResourceScope(CompanyCode: "1000"));
        Assert.False(unknownPerm.Allowed);

        var fieldResult = await svc.ApplyAsync(clerk, "analytics", new Dictionary<string, object?>
        {
            ["nationalId"] = "1234567890",
            ["salary"] = 5000m,
            ["name"] = "Ali"
        });
        Assert.Equal("***MASKED***", fieldResult.Payload["nationalId"]);
        Assert.False(fieldResult.Payload.ContainsKey("salary"));
        Assert.Equal("Ali", fieldResult.Payload["name"]);
        Assert.Contains("nationalId", fieldResult.MaskedFields);
        Assert.Contains("salary", fieldResult.OmittedFields);
    }

    [Fact]
    public async Task Identity_DoesNotLeakPermissionsOrFieldPoliciesAcrossTenants()
    {
        using var db = CreateInMemoryDb();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        db.RolePermissionEntities.Add(new RolePermissionEntity
        {
            TenantId = tenantA, Role = "CLERK", PermissionKey = "invoice.read", Effect = "ALLOW"
        });
        db.FieldPolicies.Add(new FieldPolicyEntity
        {
            TenantId = tenantA, FieldName = "nationalId", Purpose = "*", Effect = "MASK"
        });
        await db.SaveChangesAsync();

        var svc = new EnterpriseIdentityService(db);
        var actorA = new Actor(tenantA, userA, "a", new[] { "CLERK" });
        var actorB = new Actor(tenantB, userB, "b", new[] { "CLERK" });

        Assert.True((await svc.AuthorizeAsync(actorA, "invoice.read", new ResourceScope())).Allowed);
        Assert.False((await svc.AuthorizeAsync(actorB, "invoice.read", new ResourceScope())).Allowed);

        var payload = new Dictionary<string, object?> { ["nationalId"] = "1234567890" };
        var maskedForA = await svc.ApplyAsync(actorA, "report", payload);
        var unmaskedForB = await svc.ApplyAsync(actorB, "report", payload);

        Assert.Equal("***MASKED***", maskedForA.Payload["nationalId"]);
        Assert.Equal("1234567890", unmaskedForB.Payload["nationalId"]);
    }

    [Fact]
    public async Task Identity_StepUpChallengeIsSingleUse()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var svc = new EnterpriseIdentityService(db);
        var actor = new Actor(tenantId, userId, "maker", new[] { "CLERK" });

        var challenge = await svc.IssueAsync(actor, "payment.release", "treasury");
        Assert.False(await svc.ConsumeAsync(actor, "wrong.action", challenge.ChallengeId, challenge.Nonce));
        Assert.True(await svc.ConsumeAsync(actor, "payment.release", challenge.ChallengeId, challenge.Nonce));
        Assert.False(await svc.ConsumeAsync(actor, "payment.release", challenge.ChallengeId, challenge.Nonce));

        var second = await svc.IssueAsync(actor, "payment.release", "treasury");
        Assert.False(await svc.ConsumeAsync(actor, "payment.release", second.ChallengeId, "bad-nonce"));
    }
}
