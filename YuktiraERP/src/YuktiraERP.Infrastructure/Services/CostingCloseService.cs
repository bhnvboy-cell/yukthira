using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public sealed class CostingCloseService : ICostingCloseService
{
    private readonly YuktiraDbContext _db;

    public CostingCloseService(YuktiraDbContext db) => _db = db;

    private static decimal Round(decimal v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);

    public async Task<CostRollupResult> RollUpAsync(Guid tenantId, CostRollupRequest request, CancellationToken ct = default)
    {
        if (request.LotSize <= 0)
            return Fail("Lot size must be greater than zero.");
        if (request.Components.Count == 0 && request.Operations.Count == 0)
            return Fail("At least one BOM component or routing operation is required.");

        var asOf = request.AsOf ?? DateTime.UtcNow;

        var children = request.Components
            .GroupBy(c => string.IsNullOrWhiteSpace(c.ParentMaterial) ? request.MaterialCode : c.ParentMaterial!)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        // Cycle detection over the parent/child graph.
        var cycleErrors = new List<string>();
        var path = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(string material)
        {
            if (!path.Add(material))
            {
                cycleErrors.Add($"BOM cycle detected involving material '{material}'.");
                return;
            }
            if (children.TryGetValue(material, out var kids))
                foreach (var k in kids)
                    Walk(k.ComponentMaterial);
            path.Remove(material);
        }
        Walk(request.MaterialCode);
        if (cycleErrors.Count > 0)
            return new CostRollupResult(false, null, 0m, 0m, 0m, Array.Empty<CostComponentResult>(), cycleErrors);

        var materialPrices = await _db.MaterialMasters.AsNoTracking()
            .Where(m => m.TenantId == tenantId)
            .ToDictionaryAsync(m => m.Code, m => m.Price, StringComparer.OrdinalIgnoreCase, ct);

        var activityRates = await _db.CostActivityRates.AsNoTracking()
            .Where(r => r.TenantId == tenantId
                        && r.Plant == request.Plant
                        && r.ValidFrom <= asOf
                        && r.ValidTo >= asOf)
            .ToListAsync(ct);

        var components = new List<CostComponentResult>();
        var materialCost = 0m;
        var warnings = new List<string>();

        void Emit(string parent, int level)
        {
            if (!children.TryGetValue(parent, out var kids)) return;
            foreach (var c in kids)
            {
                var unitRate = c.UnitCost;
                if (unitRate == 0 && materialPrices.TryGetValue(c.ComponentMaterial, out var price))
                    unitRate = price;
                if (unitRate == 0)
                    warnings.Add($"No cost available for component '{c.ComponentMaterial}'.");

                var qty = c.QuantityPer * request.LotSize * (1 + c.ScrapPercent / 100m);
                var extended = Round(qty * unitRate);
                materialCost += extended;
                components.Add(new CostComponentResult(
                    level + 1, parent, c.ComponentMaterial, "MATERIAL", Round(qty), Round(unitRate), extended));
                Emit(c.ComponentMaterial, level + 1);
            }
        }
        Emit(request.MaterialCode, 0);

        var conversionCost = 0m;
        foreach (var op in request.Operations)
        {
            var rate = op.RatePerUnit;
            if (rate is null)
            {
                var match = activityRates
                    .Where(r => string.Equals(r.CostCenter, op.CostCenter, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(r.ActivityType, op.ActivityType, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(r => r.ValidFrom)
                    .FirstOrDefault();
                rate = match?.RatePerUnit;
            }
            if (rate is null)
            {
                warnings.Add($"No activity rate for cost center '{op.CostCenter}' / activity '{op.ActivityType}'.");
                rate = 0m;
            }
            var opCost = Round(op.Hours * rate.Value);
            conversionCost += opCost;
            components.Add(new CostComponentResult(
                1, request.MaterialCode, op.OperationId, "CONVERSION", op.Hours, Round(rate.Value), opCost));
        }

        materialCost = Round(materialCost);
        conversionCost = Round(conversionCost);
        var total = Round(materialCost + conversionCost);

        var estimate = new CostEstimateEntity
        {
            TenantId = tenantId,
            MaterialCode = request.MaterialCode,
            Plant = request.Plant,
            Currency = request.Currency,
            CostingVersion = request.CostingVersion,
            LotSize = request.LotSize,
            MaterialCost = materialCost,
            ConversionCost = conversionCost,
            StandardTotal = total,
            Status = "Estimated",
            EffectiveFrom = asOf
        };
        _db.CostEstimates.Add(estimate);
        foreach (var c in components)
        {
            _db.CostComponents.Add(new CostComponentEntity
            {
                TenantId = tenantId,
                EstimateId = estimate.Id,
                Level = c.Level,
                ParentMaterial = c.ParentMaterial,
                ComponentMaterial = c.ComponentMaterial,
                CostElement = c.CostElement,
                Quantity = c.Quantity,
                UnitRate = c.UnitRate,
                ExtendedCost = c.ExtendedCost
            });
        }
        await _db.SaveChangesAsync(ct);

        return new CostRollupResult(true, estimate.Id, materialCost, conversionCost, total, components, warnings);
    }

    public async Task<CostSettlementResult> SettleAsync(Guid tenantId, CostSettlementRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            return new CostSettlementResult(false, null, null, 0m, "Rejected", "Idempotency key is required.");

        var existing = await _db.CostSettlements.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.IdempotencyKey == request.IdempotencyKey, ct);
        if (existing != null)
            return new CostSettlementResult(
                true, existing.Id, existing.PostingId, existing.VarianceAmount, existing.Status, null);

        var variance = Round(request.ActualAmount - request.StandardAmount);

        var settlement = new CostSettlementEntity
        {
            TenantId = tenantId,
            ProductionOrder = request.ProductionOrder,
            Period = request.Period,
            LedgerCode = request.LedgerCode,
            Currency = request.Currency,
            StandardAmount = Round(request.StandardAmount),
            ActualAmount = Round(request.ActualAmount),
            VarianceAmount = variance,
            GoodQty = request.GoodQty,
            ScrapQty = request.ScrapQty,
            IdempotencyKey = request.IdempotencyKey,
            PostingId = Guid.NewGuid().ToString("N"),
            Status = "Settled"
        };
        _db.CostSettlements.Add(settlement);

        _db.CostVariances.Add(new CostVarianceEntity
        {
            TenantId = tenantId,
            SettlementId = settlement.Id,
            Category = "TOTAL",
            StandardAmount = settlement.StandardAmount,
            ActualAmount = settlement.ActualAmount,
            VarianceAmount = variance,
            Status = "Posted"
        });

        var wip = await _db.WipBalances
            .FirstOrDefaultAsync(w => w.TenantId == tenantId
                                      && w.ProductionOrder == request.ProductionOrder
                                      && w.Period == request.Period, ct);
        if (wip == null)
        {
            wip = new WipBalanceEntity
            {
                TenantId = tenantId,
                ProductionOrder = request.ProductionOrder,
                Period = request.Period,
                Currency = request.Currency,
                OpeningBalance = 0m
            };
            _db.WipBalances.Add(wip);
        }
        wip.Debits = Round(wip.Debits + settlement.ActualAmount);
        wip.Credits = Round(wip.Credits + settlement.StandardAmount);
        wip.ClosingBalance = Round(wip.OpeningBalance + wip.Debits - wip.Credits);

        if (variance != 0m)
        {
            var document = $"SETTLE-{request.ProductionOrder}-{request.Period}";
            var debitAccount = variance > 0 ? "WIP-VARIANCE" : "WIP";
            var creditAccount = variance > 0 ? "WIP" : "WIP-VARIANCE";
            var amount = Math.Abs(variance);
            _db.LedgerPostings.Add(new LedgerPostingEntity
            {
                TenantId = tenantId,
                LedgerCode = request.LedgerCode,
                DocumentNumber = document,
                PostingDate = DateTime.UtcNow,
                FiscalPeriod = request.Period,
                AccountCode = debitAccount,
                Debit = amount,
                Credit = 0m,
                CurrencyCode = request.Currency,
                Description = $"Cost settlement variance for {request.ProductionOrder}"
            });
            _db.LedgerPostings.Add(new LedgerPostingEntity
            {
                TenantId = tenantId,
                LedgerCode = request.LedgerCode,
                DocumentNumber = document,
                PostingDate = DateTime.UtcNow,
                FiscalPeriod = request.Period,
                AccountCode = creditAccount,
                Debit = 0m,
                Credit = amount,
                CurrencyCode = request.Currency,
                Description = $"Cost settlement variance for {request.ProductionOrder}"
            });
        }

        await _db.SaveChangesAsync(ct);
        return new CostSettlementResult(true, settlement.Id, settlement.PostingId, variance, settlement.Status, null);
    }

    private static CostRollupResult Fail(string error) =>
        new(false, null, 0m, 0m, 0m, Array.Empty<CostComponentResult>(), new[] { error });
}
