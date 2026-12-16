using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public sealed class ConditionPricingService : IConditionPricingService
{
    private readonly YuktiraDbContext _db;

    public ConditionPricingService(YuktiraDbContext db) => _db = db;

    private static bool DimMatches(string recordValue, string? contextValue)
    {
        if (string.IsNullOrWhiteSpace(recordValue) || recordValue == "*") return true;
        return string.Equals(recordValue, contextValue ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private static int Specificity(ConditionRecordEntity r)
    {
        var n = 0;
        if (r.MaterialCode != "*" && r.MaterialCode != "") n++;
        if (r.MaterialGroup != "*" && r.MaterialGroup != "") n++;
        if (r.CustomerCode != "*" && r.CustomerCode != "") n++;
        if (r.CustomerGroup != "*" && r.CustomerGroup != "") n++;
        if (r.SalesOrg != "*" && r.SalesOrg != "") n++;
        if (r.DistributionChannel != "*" && r.DistributionChannel != "") n++;
        if (r.Plant != "*" && r.Plant != "") n++;
        return n;
    }

    public async Task<ConditionPricingResult> SimulateAsync(
        Guid tenantId,
        PriceContext context,
        DateTime asOf,
        string? idempotencyKey = null,
        bool persistTrace = false,
        CancellationToken ct = default)
    {
        if (context.Quantity <= 0)
            return Fail(context, "Quantity must be greater than zero.");
        if (string.IsNullOrWhiteSpace(context.Currency))
            return Fail(context, "Currency is required.");

        // Idempotent replay
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existing = await _db.PriceRequests.AsNoTracking()
                .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.IdempotencyKey == idempotencyKey, ct);
            if (existing != null)
            {
                var stored = await _db.PriceTraces.AsNoTracking()
                    .Where(t => t.TenantId == tenantId && t.RequestId == existing.Id)
                    .OrderBy(t => t.Step)
                    .ToListAsync(ct);
                var steps = stored.Select(t => new PriceTraceStep(
                    t.Step, t.ConditionType, t.RecordId, t.Base, t.Rate, t.Amount,
                    t.Currency, t.BeforeAmount, t.AfterAmount, t.SkipReason)).ToList();
                var replayedBase = steps.FirstOrDefault(s => string.Equals(s.ConditionType, "PR00", StringComparison.OrdinalIgnoreCase))?.Amount
                    ?? steps.FirstOrDefault()?.Amount ?? 0m;
                var replayedTax = 0m;
                var replayedRebate = 0m;
                try
                {
                    using var doc = JsonDocument.Parse(existing.OrderContextJson);
                    if (doc.RootElement.TryGetProperty("tax", out var taxEl) && taxEl.TryGetDecimal(out var parsedTax))
                        replayedTax = parsedTax;
                    if (doc.RootElement.TryGetProperty("rebate", out var rebateEl) && rebateEl.TryGetDecimal(out var parsedRebate))
                        replayedRebate = parsedRebate;
                }
                catch (JsonException) { /* legacy payload without tax/rebate */ }

                return new ConditionPricingResult(
                    true, replayedBase, existing.NetAmount, replayedTax, replayedRebate,
                    existing.Currency, steps, Array.Empty<string>());
            }
        }

        var types = await _db.ConditionTypes.AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToListAsync(ct);
        if (types.Count == 0)
            return Fail(context, "No condition types are configured for this tenant.");
        var typeByCode = types.ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);

        var sequences = await _db.AccessSequences.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Active)
            .OrderBy(s => s.Priority)
            .ToListAsync(ct);

        var records = await _db.ConditionRecords.AsNoTracking()
            .Where(r => r.TenantId == tenantId
                        && r.Status == "Active"
                        && r.DeletedAt == null
                        && r.ValidFrom <= asOf
                        && r.ValidTo >= asOf)
            .ToListAsync(ct);

        var matching = records.Where(r =>
            DimMatches(r.MaterialCode, context.MaterialCode) &&
            DimMatches(r.MaterialGroup, context.MaterialGroup) &&
            DimMatches(r.CustomerCode, context.CustomerCode) &&
            DimMatches(r.CustomerGroup, context.CustomerGroup) &&
            DimMatches(r.SalesOrg, context.SalesOrg) &&
            DimMatches(r.DistributionChannel, context.DistributionChannel) &&
            DimMatches(r.Plant, context.Plant)).ToList();

        var rejected = new List<string>();
        bool CurrencyOk(ConditionRecordEntity r) =>
            string.IsNullOrWhiteSpace(r.Currency) ||
            string.Equals(r.Currency, context.Currency, StringComparison.OrdinalIgnoreCase);
        bool UomOk(ConditionRecordEntity r) =>
            string.IsNullOrWhiteSpace(r.Uom) ||
            string.Equals(r.Uom, context.Uom, StringComparison.OrdinalIgnoreCase);

        foreach (var r in matching.Where(r => !CurrencyOk(r) || !UomOk(r)))
            rejected.Add($"{r.ConditionTypeCode}: currency/UOM conversion missing ({r.Currency}/{r.Uom} vs {context.Currency}/{context.Uom}).");

        var eligible = matching.Where(r => CurrencyOk(r) && UomOk(r)).ToList();
        if (eligible.Count == 0)
            return Fail(context, rejected.Count > 0
                ? string.Join(" ", rejected)
                : "No active condition records match the request context.");

        var scaleByRecord = (await _db.ConditionScales.AsNoTracking()
                .Where(s => s.TenantId == tenantId)
                .ToListAsync(ct))
            .GroupBy(s => s.RecordId)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.FromQuantity).ToList());

        var trace = new List<PriceTraceStep>();
        var stepNo = 0;
        var tax = 0m;
        var running = context.BaseUnitPrice.HasValue
            ? Round(context.BaseUnitPrice.Value * context.Quantity)
            : 0m;
        var baseAmount = running;

        // If sequences are not configured, synthesize a default sequence over all records.
        if (sequences.Count == 0)
        {
            var synthetic = eligible
                .GroupBy(r => r.ConditionTypeCode)
                .OrderBy(g => g.Key)
                .Select(g => (Code: "DEFAULT", TypeCode: g.Key, Steps: g.ToList()))
                .ToList();
            foreach (var seq in synthetic)
            {
                var chosen = seq.Steps
                    .OrderByDescending(Specificity)
                    .ThenBy(r => r.Priority)
                    .ThenByDescending(r => r.ValidFrom)
                    .First();
                ApplyStep(chosen, typeByCode, scaleByRecord, context, ref running, ref tax, ref stepNo, trace, null);
            }
        }
        else
        {
            var seqIds = sequences.Select(s => s.Id).ToList();
            var allSteps = await _db.AccessSteps.AsNoTracking()
                .Where(s => s.TenantId == tenantId && seqIds.Contains(s.SequenceId))
                .ToListAsync(ct);

            foreach (var seq in sequences)
            {
                var steps = allSteps.Where(s => s.SequenceId == seq.Id).OrderBy(s => s.StepNo).ToList();
                foreach (var step in steps)
                {
                    var candidates = eligible
                        .Where(r => string.Equals(r.ConditionTypeCode, step.ConditionTypeCode, StringComparison.OrdinalIgnoreCase))
                        .Where(r => string.IsNullOrWhiteSpace(r.SequenceCode) ||
                                    string.Equals(r.SequenceCode, seq.Code, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(Specificity)
                        .ThenBy(r => r.Priority)
                        .ThenByDescending(r => r.ValidFrom)
                        .ToList();

                    if (candidates.Count == 0)
                        continue;

                    ApplyStep(candidates[0], typeByCode, scaleByRecord, context, ref running, ref tax, ref stepNo, trace, null);
                    if (step.ExclusiveAccess) break;
                }
            }
        }

        if (stepNo == 0)
            return Fail(context, rejected.Count > 0 ? string.Join(" ", rejected) : "No applicable pricing conditions produced a result.");

        var rebate = await ComputeRebateAsync(tenantId, context, running, asOf, ct);

        if (persistTrace || !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var key = string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey!;
            var request = new PriceRequestEntity
            {
                TenantId = tenantId,
                IdempotencyKey = key,
                RequestHash = Hash($"{context}|{asOf:O}"),
                Currency = context.Currency,
                NetAmount = Round(running),
                OrderContextJson = JsonSerializer.Serialize(new { baseAmount, rebate, net = running, tax })
            };
            _db.PriceRequests.Add(request);
            foreach (var t in trace)
            {
                _db.PriceTraces.Add(new PriceTraceEntity
                {
                    TenantId = tenantId,
                    RequestId = request.Id,
                    Step = t.Step,
                    ConditionType = t.ConditionType,
                    RecordId = t.RecordId,
                    Base = t.Base,
                    Rate = t.Rate,
                    Amount = t.Amount,
                    Currency = t.Currency,
                    BeforeAmount = t.BeforeAmount,
                    AfterAmount = t.AfterAmount,
                    SkipReason = t.SkipReason ?? ""
                });
            }
            await _db.SaveChangesAsync(ct);
        }

        var reportedBase = trace
            .FirstOrDefault(t => string.Equals(t.ConditionType, "PR00", StringComparison.OrdinalIgnoreCase))?.Amount
            ?? baseAmount;

        return new ConditionPricingResult(
            true, reportedBase, Round(running), Round(tax), rebate, context.Currency, trace, rejected);
    }

    private static bool IsTaxCondition(ConditionTypeEntity? type, string conditionTypeCode)
    {
        if (type != null && string.Equals(type.AccountKey, "MWS", StringComparison.OrdinalIgnoreCase))
            return true;
        return string.Equals(conditionTypeCode, "MWST", StringComparison.OrdinalIgnoreCase)
               || string.Equals(conditionTypeCode, "TAX", StringComparison.OrdinalIgnoreCase);
    }

    private static void ApplyStep(
        ConditionRecordEntity record,
        IReadOnlyDictionary<string, ConditionTypeEntity> typeByCode,
        IReadOnlyDictionary<Guid, List<ConditionScaleEntity>> scaleByRecord,
        PriceContext context,
        ref decimal running,
        ref decimal tax,
        ref int stepNo,
        List<PriceTraceStep> trace,
        string? skipReason)
    {
        typeByCode.TryGetValue(record.ConditionTypeCode, out var type);
        var calculationType = type?.CalculationType ?? "AMOUNT";
        var polarity = type?.Polarity ?? "ADDITIVE";

        var rate = record.Rate;
        var amountSeed = record.Amount;
        if (scaleByRecord.TryGetValue(record.Id, out var scales) && scales.Count > 0)
        {
            var scale = scales.LastOrDefault(s => s.FromQuantity <= context.Quantity) ?? scales[0];
            rate = scale.Rate != 0 ? scale.Rate : rate;
            amountSeed = scale.Amount != 0 ? scale.Amount : amountSeed;
        }

        decimal amount;
        switch (calculationType.ToUpperInvariant())
        {
            case "PERCENT":
                rate = record.PercentageValue != 0 ? record.PercentageValue : rate;
                amount = running * rate / 100m;
                break;
            case "QUANTITY":
                rate = record.PerUnit != 0 ? record.PerUnit : rate;
                amount = rate * context.Quantity;
                break;
            default: // AMOUNT
                amount = (amountSeed != 0 ? amountSeed : rate) * context.Quantity;
                break;
        }
        amount = Round(amount);

        var isTax = IsTaxCondition(type, record.ConditionTypeCode);
        var before = running;
        if (isTax)
        {
            // Tax is reported separately and must never inflate the net amount.
            tax = Round(tax + amount);
        }
        else if (type?.Statistical != true)
        {
            running += string.Equals(polarity, "SUBTRACTIVE", StringComparison.OrdinalIgnoreCase)
                ? -amount
                : amount;
            running = Round(running);
        }

        stepNo++;
        trace.Add(new PriceTraceStep(
            stepNo,
            record.ConditionTypeCode,
            record.Id,
            Round(context.Quantity),
            rate,
            amount,
            string.IsNullOrWhiteSpace(record.Currency) ? context.Currency : record.Currency,
            before,
            isTax ? before : running,
            skipReason));
    }

    private async Task<decimal> ComputeRebateAsync(Guid tenantId, PriceContext context, decimal net, DateTime asOf, CancellationToken ct)
    {
        var agreements = await _db.Set<RebateAgreementEntity>().AsNoTracking()
            .Where(a => a.TenantId == tenantId
                        && a.Status == "Active"
                        && a.ValidFrom <= asOf
                        && a.ValidTo >= asOf
                        && (a.CustomerCode == context.CustomerCode || a.CustomerCode == "*" || a.CustomerCode == "")
                        && (a.MaterialGroup == "*" || a.MaterialGroup == "" || a.MaterialGroup == context.MaterialGroup))
            .ToListAsync(ct);
        if (agreements.Count == 0) return 0m;
        return Round(agreements.Sum(a => net * a.RebatePercent / 100m));
    }

    public async Task<Guid> CreateConditionRecordAsync(Guid tenantId, CreateConditionRecordRequest request, CancellationToken ct = default)
    {
        var record = new ConditionRecordEntity
        {
            TenantId = tenantId,
            ConditionTypeCode = request.ConditionTypeCode,
            SequenceCode = request.SequenceCode,
            Priority = request.Priority,
            Currency = request.Currency,
            Uom = request.Uom,
            ValidFrom = request.ValidFrom,
            ValidTo = request.ValidTo,
            CustomerCode = request.CustomerCode,
            CustomerGroup = request.CustomerGroup,
            MaterialCode = request.MaterialCode,
            MaterialGroup = request.MaterialGroup,
            SalesOrg = request.SalesOrg,
            DistributionChannel = request.DistributionChannel,
            Plant = request.Plant,
            Rate = request.Rate,
            Amount = request.Amount,
            PercentageValue = request.PercentageValue,
            PerUnit = request.PerUnit
        };
        _db.ConditionRecords.Add(record);
        if (request.Scales != null)
        {
            foreach (var s in request.Scales)
                _db.ConditionScales.Add(new ConditionScaleEntity
                {
                    TenantId = tenantId,
                    RecordId = record.Id,
                    FromQuantity = s.FromQuantity,
                    Rate = s.Rate,
                    Amount = s.Amount
                });
        }
        await _db.SaveChangesAsync(ct);
        return record.Id;
    }

    public async Task<RebateSettlementResult> SettleRebateAccrualAsync(
        Guid tenantId,
        RebateSettlementRequest request,
        CancellationToken ct = default)
    {
        if (request.EligibleNet <= 0m)
            return new RebateSettlementResult(false, null, null, 0m, false, "EligibleNet must be greater than zero.");
        if (string.IsNullOrWhiteSpace(request.Currency))
            return new RebateSettlementResult(false, null, null, 0m, false, "Currency is required.");
        if (string.IsNullOrWhiteSpace(request.FiscalPeriod))
            return new RebateSettlementResult(false, null, null, 0m, false, "FiscalPeriod is required.");

        var existing = await _db.RebateAccruals.AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.TenantId == tenantId &&
                r.AgreementId == request.AgreementId &&
                r.SourceInvoiceId == request.SourceInvoiceId &&
                r.PostedJournalId != null, ct);
        if (existing is not null)
        {
            return new RebateSettlementResult(true, existing.Id, existing.PostedJournalId, existing.Accrual, true, null);
        }

        var agreement = await _db.Set<RebateAgreementEntity>()
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == request.AgreementId, ct);
        if (agreement is null)
            return new RebateSettlementResult(false, null, null, 0m, false, "Rebate agreement not found.");
        if (!string.Equals(agreement.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return new RebateSettlementResult(false, null, null, 0m, false, $"Rebate agreement is not Active (status: {agreement.Status}).");

        var asOf = request.AsOf ?? DateTime.UtcNow;
        if (asOf < agreement.ValidFrom || asOf > agreement.ValidTo)
            return new RebateSettlementResult(false, null, null, 0m, false, "Settlement date is outside rebate agreement validity.");

        var computed = Round(request.EligibleNet * agreement.RebatePercent / 100m);
        if (request.AgreementCap.HasValue)
        {
            var remaining = Math.Max(0m, Round(request.AgreementCap.Value - agreement.SettledAmount));
            if (remaining <= 0m)
                return new RebateSettlementResult(false, null, null, 0m, false, "Rebate agreement cap is exhausted.");
            computed = Math.Min(computed, remaining);
        }

        var journalId = Guid.NewGuid();
        var docNo = $"REB-{agreement.AgreementNumber}-{request.SourceInvoiceId.ToString("N")[..8]}";

        var accrual = new RebateAccrualEntity
        {
            TenantId = tenantId,
            AgreementId = agreement.Id,
            SourceInvoiceId = request.SourceInvoiceId,
            EligibleNet = Round(request.EligibleNet),
            Accrual = computed,
            PostedJournalId = journalId
        };
        _db.RebateAccruals.Add(accrual);

        agreement.AccruedAmount = Round(agreement.AccruedAmount + computed);
        agreement.SettledAmount = Round(agreement.SettledAmount + computed);
        agreement.Version += 1;

        _db.LedgerPostings.Add(new LedgerPostingEntity
        {
            TenantId = tenantId,
            LedgerCode = request.LedgerCode,
            DocumentNumber = docNo,
            PostingDate = asOf,
            FiscalPeriod = request.FiscalPeriod,
            AccountCode = "REBATE-EXPENSE",
            Debit = computed,
            Credit = 0m,
            CurrencyCode = request.Currency,
            Description = $"Rebate settlement for agreement {agreement.AgreementNumber}"
        });
        _db.LedgerPostings.Add(new LedgerPostingEntity
        {
            TenantId = tenantId,
            LedgerCode = request.LedgerCode,
            DocumentNumber = docNo,
            PostingDate = asOf,
            FiscalPeriod = request.FiscalPeriod,
            AccountCode = "REBATE-LIABILITY",
            Debit = 0m,
            Credit = computed,
            CurrencyCode = request.Currency,
            Description = $"Rebate settlement for agreement {agreement.AgreementNumber}"
        });

        await _db.SaveChangesAsync(ct);
        return new RebateSettlementResult(true, accrual.Id, journalId, computed, false, null);
    }

    private static decimal Round(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static ConditionPricingResult Fail(PriceContext context, string error) =>
        new(false, 0m, 0m, 0m, 0m, context.Currency, Array.Empty<PriceTraceStep>(), new[] { error });
}
