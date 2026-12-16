using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Text.Json;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public record PricingConditionTrace(string Step, string ConditionType, decimal RateOrAmount, decimal RunningTotal);
public record PricingSimulationResult(decimal BaseTotal, decimal DiscountAmount, decimal FreightAmount, decimal TaxAmount, decimal NetTotal, decimal RebateAccrual, List<PricingConditionTrace> Trace);
public record AtpAllocationResult(decimal OnHand, decimal Reserved, decimal AvailableToPromise, decimal AllocationRemaining, decimal ConfirmedQty, decimal BackorderQty);

public interface IPhase5CommercialService
{
    Task<PricingSimulationResult> SimulatePricingAsync(Guid tenantId, string customerCode, string materialCode, decimal quantity, decimal unitPrice, decimal freightPercent = 0m, decimal taxPercent = 18m, CancellationToken ct = default);
    Task<RebateAgreementEntity> AccrueRebateAsync(Guid tenantId, Guid agreementId, decimal eligibleSalesAmount, bool settle = false, CancellationToken ct = default);
    Task<AtpAllocationResult> CheckAtpAndConsumeAllocationAsync(Guid tenantId, string materialCode, string customerGroup, string period, decimal requestedQty, bool consume = false, CancellationToken ct = default);
    Task<ProcurementBidEntity> ScoreAndAwardRfxAsync(Guid tenantId, Guid rfxId, CancellationToken ct = default);
    Task<SupplierEvaluationEntity> EvaluateSupplierAsync(Guid tenantId, string vendorCode, decimal qualityScore, decimal deliveryScore, decimal priceScore, decimal autoBlockBelow = 50m, CancellationToken ct = default);
    Task<IReadOnlyList<VendorEntity>> FindPotentialDuplicateVendorsAsync(Guid tenantId, string vendorName, string taxId, CancellationToken ct = default);

    // Wave 2 depth: atomic ATP reserve / confirm / release with expiry
    Task<AtpReservationEntity> ReserveAtpAsync(Guid tenantId, string materialCode, string customerGroup, string period,
        decimal quantity, DateTime expiresAtUtc, string reservationNumber = "", CancellationToken ct = default);
    Task<AtpReservationEntity> ConfirmAtpAsync(Guid tenantId, Guid reservationId, CancellationToken ct = default);
    Task<AtpReservationEntity> ReleaseAtpAsync(Guid tenantId, Guid reservationId, bool asBackorder = false, CancellationToken ct = default);
    Task<int> ExpireAtpReservationsAsync(Guid tenantId, DateTime asOfUtc, CancellationToken ct = default);

    // Wave 2 depth: CPQ constraint/rule engine and quote snapshots
    Task<(bool IsValid, IReadOnlyList<string> Violations)> ValidateCpQConfigurationAsync(
        Guid tenantId, string productCode, IReadOnlyDictionary<string, string> selections, CancellationToken ct = default);
    Task<decimal> PriceCpQConfigurationAsync(
        Guid tenantId, string productCode, IReadOnlyDictionary<string, string> selections, decimal basePrice, CancellationToken ct = default);
    Task<CpQQuoteSnapshotEntity> CreateCpQQuoteSnapshotAsync(
        Guid tenantId, string quoteNumber, string productCode, IReadOnlyDictionary<string, string> selections,
        decimal basePrice, string createdBy, CancellationToken ct = default);

    // Wave 2 depth: drop-ship / consignment ownership
    Task<InventoryOwnershipEntity> RecordDropShipAsync(Guid tenantId, string documentNumber, string materialCode,
        decimal quantity, string customerCode, string locationCode, CancellationToken ct = default);
    Task<InventoryOwnershipEntity> RecordConsignmentAsync(Guid tenantId, string documentNumber, string materialCode,
        decimal quantity, string ownerType, string ownerCode, string locationCode, CancellationToken ct = default);
    Task<InventoryOwnershipEntity> TransferInventoryOwnershipAsync(Guid tenantId, Guid ownershipId,
        string newOwnerType, string newOwnerCode, decimal quantity, CancellationToken ct = default);

    // Wave 2 depth: contract release ceilings
    Task<ContractReleaseEntity> ReleaseFromContractAsync(Guid tenantId, Guid contractId, string releaseNumber,
        decimal amountOrQty, string releasedBy, CancellationToken ct = default);

    // Wave 2 depth: RFx segregation-of-duties award
    Task<ProcurementBidEntity> AwardRfxWithSodAsync(Guid tenantId, Guid rfxId, string approvedBy,
        DateTime? asOfUtc = null, CancellationToken ct = default);

    // Wave 2 depth: subcontracted component genealogy
    Task<SubcontractComponentEntity> RecordSubcontractConsumptionAsync(Guid tenantId, string parentMaterialCode,
        string componentMaterialCode, string batchNumber, string supplierCode, string workOrderNumber,
        decimal quantityConsumed, string genealogyJson = "[]", CancellationToken ct = default);
    Task<IReadOnlyList<SubcontractComponentEntity>> GetSubcontractGenealogyAsync(Guid tenantId, string parentMaterialCode, CancellationToken ct = default);
}

public class Phase5CommercialService : IPhase5CommercialService
{
    private readonly YuktiraDbContext _db;

    public Phase5CommercialService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<PricingSimulationResult> SimulatePricingAsync(
        Guid tenantId, string customerCode, string materialCode, decimal quantity, decimal unitPrice,
        decimal freightPercent = 0m, decimal taxPercent = 18m, CancellationToken ct = default)
    {
        var trace = new List<PricingConditionTrace>();
        var baseTotal = Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);
        trace.Add(new("10", "PR00_BASE_PRICE", baseTotal, baseTotal));

        // Quantity scale discount (5% >= 100 units, 10% >= 500 units)
        decimal discountPct = quantity >= 500 ? 0.10m : quantity >= 100 ? 0.05m : 0m;
        var discountAmt = Math.Round(baseTotal * discountPct, 2, MidpointRounding.AwayFromZero);
        var afterDisc = baseTotal - discountAmt;
        trace.Add(new("20", "K004_SCALE_DISCOUNT", -discountAmt, afterDisc));

        var freightAmt = Math.Round(afterDisc * (freightPercent / 100m), 2, MidpointRounding.AwayFromZero);
        var taxable = afterDisc + freightAmt;
        trace.Add(new("30", "KF00_FREIGHT", freightAmt, taxable));

        var taxAmt = Math.Round(taxable * (taxPercent / 100m), 2, MidpointRounding.AwayFromZero);
        var netTotal = taxable + taxAmt;
        trace.Add(new("40", "MWST_TAX", taxAmt, netTotal));

        var rebate = await _db.RebateAgreements.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.CustomerCode == customerCode && r.Status == "Active", ct);
        var rebateAccrual = rebate != null ? Math.Round(afterDisc * (rebate.RebatePercent / 100m), 2, MidpointRounding.AwayFromZero) : 0m;
        if (rebateAccrual > 0)
            trace.Add(new("50", "BO01_REBATE_ACCRUAL", rebateAccrual, netTotal));

        return new PricingSimulationResult(baseTotal, discountAmt, freightAmt, taxAmt, netTotal, rebateAccrual, trace);
    }

    public async Task<RebateAgreementEntity> AccrueRebateAsync(Guid tenantId, Guid agreementId, decimal eligibleSalesAmount, bool settle = false, CancellationToken ct = default)
    {
        var ag = await _db.RebateAgreements.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == agreementId, ct)
            ?? throw new InvalidOperationException("Rebate agreement not found.");

        ag.AccruedAmount += Math.Round(eligibleSalesAmount * (ag.RebatePercent / 100m), 2, MidpointRounding.AwayFromZero);
        if (settle)
        {
            ag.SettledAmount = ag.AccruedAmount;
            ag.Status = "Settled";
        }
        await _db.SaveChangesAsync(ct);
        return ag;
    }

    public async Task<AtpAllocationResult> CheckAtpAndConsumeAllocationAsync(
        Guid tenantId, string materialCode, string customerGroup, string period, decimal requestedQty, bool consume = false, CancellationToken ct = default)
    {
        var material = await _db.MaterialMasters.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.Code == materialCode, ct);
        var onHand = material?.Stock ?? 0m;

        var reserved = material == null ? 0m : await _db.StockReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.MaterialId == material.Id && r.Status == "Active")
            .SumAsync(r => r.Quantity, ct);

        var atp = Math.Max(0m, onHand - reserved);

        var allocRule = await _db.ProductAllocationRules.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.MaterialCode == materialCode && a.Period == period &&
                                      (a.CustomerGroup == customerGroup || a.CustomerGroup == "*"), ct);

        var allocRemaining = allocRule != null ? Math.Max(0m, allocRule.AllocatedQty - allocRule.ConsumedQty) : atp;
        var confirmed = Math.Min(requestedQty, Math.Min(atp, allocRemaining));
        var backorder = Math.Max(0m, requestedQty - confirmed);

        if (consume && allocRule != null && confirmed > 0)
        {
            allocRule.ConsumedQty += confirmed;
            await _db.SaveChangesAsync(ct);
        }

        return new AtpAllocationResult(onHand, reserved, atp, allocRemaining, confirmed, backorder);
    }

    public async Task<ProcurementBidEntity> ScoreAndAwardRfxAsync(Guid tenantId, Guid rfxId, CancellationToken ct = default)
    {
        var rfx = await _db.ProcurementRfx.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == rfxId, ct)
            ?? throw new InvalidOperationException("RFx event not found.");

        var bids = await _db.ProcurementBids.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.RfxId == rfxId)
            .ToListAsync(ct);

        if (bids.Count == 0)
            throw new InvalidOperationException("No bids submitted for RFx.");

        var minPrice = bids.Min(b => b.UnitPrice);
        var minLead = Math.Max(1, bids.Min(b => b.LeadTimeDays));

        foreach (var b in bids)
        {
            var priceScore = b.UnitPrice > 0 ? (minPrice / b.UnitPrice) * 100m : 0m;
            var leadScore = b.LeadTimeDays > 0 ? ((decimal)minLead / b.LeadTimeDays) * 100m : 100m;
            b.CompositeScore = Math.Round(priceScore * 0.50m + b.QualityRating * 0.30m + leadScore * 0.20m, 2);
            b.IsAwarded = false;
        }

        var winner = bids.OrderByDescending(b => b.CompositeScore).First();
        winner.IsAwarded = true;
        rfx.Status = "Awarded";
        rfx.AwardedVendorCode = winner.VendorCode;

        await _db.SaveChangesAsync(ct);
        return winner;
    }

    public async Task<SupplierEvaluationEntity> EvaluateSupplierAsync(
        Guid tenantId, string vendorCode, decimal qualityScore, decimal deliveryScore, decimal priceScore,
        decimal autoBlockBelow = 50m, CancellationToken ct = default)
    {
        var overall = Math.Round(qualityScore * 0.40m + deliveryScore * 0.40m + priceScore * 0.20m, 2);
        var blocked = overall < autoBlockBelow;

        var eval = new SupplierEvaluationEntity
        {
            TenantId = tenantId,
            VendorCode = vendorCode,
            QualityScore = qualityScore,
            DeliveryScore = deliveryScore,
            PriceScore = priceScore,
            OverallScore = overall,
            IsBlocked = blocked,
            BlockReason = blocked ? $"Composite score {overall} below threshold {autoBlockBelow}" : ""
        };
        _db.SupplierEvaluations.Add(eval);
        await _db.SaveChangesAsync(ct);
        return eval;
    }

    public async Task<IReadOnlyList<VendorEntity>> FindPotentialDuplicateVendorsAsync(
        Guid tenantId, string vendorName, string taxId, CancellationToken ct = default)
    {
        var vendors = await _db.Vendors.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId)
            .ToListAsync(ct);

        var normName = vendorName.Trim().ToLowerInvariant();
        var normTax = taxId.Trim().ToLowerInvariant();

        return vendors.Where(v =>
            (!string.IsNullOrEmpty(normTax) && v.TaxId.Trim().Equals(normTax, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(normName) && v.Name.Trim().ToLowerInvariant().Contains(normName)))
            .ToList();
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> AtpLocks = new();

    public async Task<AtpReservationEntity> ReserveAtpAsync(
        Guid tenantId, string materialCode, string customerGroup, string period,
        decimal quantity, DateTime expiresAtUtc, string reservationNumber = "", CancellationToken ct = default)
    {
        if (quantity <= 0m)
            throw new InvalidOperationException("Requested ATP quantity must be positive.");

        var gate = AtpLocks.GetOrAdd($"{tenantId}:{materialCode}", _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var now = DateTime.UtcNow;
            var active = await _db.AtpReservations.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenantId && r.MaterialCode == materialCode
                            && (r.Status == "Reserved" || r.Status == "Confirmed"))
                .ToListAsync(ct);

            foreach (var stale in active.Where(r => r.ExpiresAtUtc <= now))
                stale.Status = "Expired";

            var reserved = active.Where(r => r.Status != "Expired").Sum(r => r.ConfirmedQuantity);
            var material = await _db.MaterialMasters.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.Code == materialCode, ct);
            var atp = Math.Max(0m, (material?.Stock ?? 0m) - reserved);

            var confirmed = Math.Min(quantity, atp);
            var backorder = Math.Max(0m, quantity - confirmed);

            var reservation = new AtpReservationEntity
            {
                TenantId = tenantId,
                ReservationNumber = string.IsNullOrWhiteSpace(reservationNumber) ? $"ATP-{DateTime.UtcNow:yyyyMMddHHmmssfff}" : reservationNumber,
                MaterialCode = materialCode,
                CustomerGroup = customerGroup,
                Period = period,
                Quantity = quantity,
                ConfirmedQuantity = confirmed,
                BackorderQuantity = backorder,
                Status = confirmed > 0m ? "Reserved" : "Backordered",
                ExpiresAtUtc = expiresAtUtc
            };
            _db.AtpReservations.Add(reservation);
            await _db.SaveChangesAsync(ct);
            return reservation;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<AtpReservationEntity> ConfirmAtpAsync(Guid tenantId, Guid reservationId, CancellationToken ct = default)
    {
        var reservation = await _db.AtpReservations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == reservationId, ct)
            ?? throw new InvalidOperationException("ATP reservation not found.");

        if (reservation.ExpiresAtUtc <= DateTime.UtcNow)
        {
            reservation.Status = "Expired";
            await _db.SaveChangesAsync(ct);
            throw new InvalidOperationException("ATP reservation has expired.");
        }

        if (reservation.Status == "Released")
            throw new InvalidOperationException("Released reservation cannot be confirmed.");

        reservation.Status = "Confirmed";
        await _db.SaveChangesAsync(ct);
        return reservation;
    }

    public async Task<AtpReservationEntity> ReleaseAtpAsync(Guid tenantId, Guid reservationId, bool asBackorder = false, CancellationToken ct = default)
    {
        var reservation = await _db.AtpReservations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == reservationId, ct)
            ?? throw new InvalidOperationException("ATP reservation not found.");

        reservation.Status = "Released";
        if (asBackorder)
            reservation.BackorderQuantity = Math.Max(reservation.BackorderQuantity, reservation.Quantity - reservation.ConfirmedQuantity);
        await _db.SaveChangesAsync(ct);
        return reservation;
    }

    public async Task<int> ExpireAtpReservationsAsync(Guid tenantId, DateTime asOfUtc, CancellationToken ct = default)
    {
        var expired = await _db.AtpReservations.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && (r.Status == "Reserved" || r.Status == "Confirmed") && r.ExpiresAtUtc <= asOfUtc)
            .ToListAsync(ct);

        foreach (var r in expired)
            r.Status = "Expired";

        if (expired.Count > 0)
            await _db.SaveChangesAsync(ct);
        return expired.Count;
    }

    public async Task<(bool IsValid, IReadOnlyList<string> Violations)> ValidateCpQConfigurationAsync(
        Guid tenantId, string productCode, IReadOnlyDictionary<string, string> selections, CancellationToken ct = default)
    {
        var rules = await _db.CpQRules.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ProductCode == productCode && r.IsActive)
            .ToListAsync(ct);

        var violations = new List<string>();
        foreach (var rule in rules)
        {
            var (constraintValue, min, max) = ReadConstraint(rule.ConstraintJson);

            switch (rule.RuleType.ToUpperInvariant())
            {
                case "REQUIRES":
                    if (!selections.TryGetValue(rule.Characteristic, out var required) || (!string.IsNullOrEmpty(constraintValue) && !string.Equals(required, constraintValue, StringComparison.OrdinalIgnoreCase)))
                        violations.Add($"'{rule.Characteristic}' requires value '{constraintValue}' ({rule.RuleCode}).");
                    break;
                case "EXCLUDES":
                    if (selections.TryGetValue(rule.Characteristic, out var excluded) && string.Equals(excluded, constraintValue, StringComparison.OrdinalIgnoreCase))
                        violations.Add($"'{rule.Characteristic}={excluded}' is excluded by rule {rule.RuleCode}.");
                    break;
                case "MIN":
                    if (selections.TryGetValue(rule.Characteristic, out var minVal) && decimal.TryParse(minVal, out var minNum)
                        && min.HasValue && minNum < min.Value)
                        violations.Add($"'{rule.Characteristic}' must be >= {min.Value} ({rule.RuleCode}).");
                    break;
                case "MAX":
                    if (selections.TryGetValue(rule.Characteristic, out var maxVal) && decimal.TryParse(maxVal, out var maxNum)
                        && max.HasValue && maxNum > max.Value)
                        violations.Add($"'{rule.Characteristic}' must be <= {max.Value} ({rule.RuleCode}).");
                    break;
            }
        }

        return (violations.Count == 0, violations);
    }

    public async Task<decimal> PriceCpQConfigurationAsync(
        Guid tenantId, string productCode, IReadOnlyDictionary<string, string> selections, decimal basePrice, CancellationToken ct = default)
    {
        var rules = await _db.CpQRules.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ProductCode == productCode && r.IsActive && r.RuleType == "PRICE")
            .ToListAsync(ct);

        var total = basePrice;
        foreach (var rule in rules)
        {
            var (constraintValue, _, _) = ReadConstraint(rule.ConstraintJson);
            var applies = string.IsNullOrEmpty(rule.Characteristic)
                          || (selections.TryGetValue(rule.Characteristic, out var selected) && string.Equals(selected, constraintValue, StringComparison.OrdinalIgnoreCase));
            if (applies)
                total += rule.PriceAdjustment;
        }

        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    public async Task<CpQQuoteSnapshotEntity> CreateCpQQuoteSnapshotAsync(
        Guid tenantId, string quoteNumber, string productCode, IReadOnlyDictionary<string, string> selections,
        decimal basePrice, string createdBy, CancellationToken ct = default)
    {
        var (isValid, violations) = await ValidateCpQConfigurationAsync(tenantId, productCode, selections, ct);
        if (!isValid)
            throw new InvalidOperationException("CPQ configuration is not satisfiable: " + string.Join("; ", violations));

        var price = await PriceCpQConfigurationAsync(tenantId, productCode, selections, basePrice, ct);
        var rules = await _db.CpQRules.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ProductCode == productCode && r.IsActive)
            .ToListAsync(ct);

        var snapshot = new CpQQuoteSnapshotEntity
        {
            TenantId = tenantId,
            QuoteNumber = quoteNumber,
            ProductCode = productCode,
            ConfigurationJson = JsonSerializer.Serialize(selections),
            PricedTotal = price,
            RuleVersion = rules.Count == 0 ? 0 : rules.Max(r => r.RuleVersion),
            Status = "Snapshotted",
            CreatedBy = createdBy
        };
        _db.CpQQuoteSnapshots.Add(snapshot);
        await _db.SaveChangesAsync(ct);
        return snapshot;
    }

    public async Task<InventoryOwnershipEntity> RecordDropShipAsync(
        Guid tenantId, string documentNumber, string materialCode, decimal quantity, string customerCode,
        string locationCode, CancellationToken ct = default)
    {
        if (quantity <= 0m)
            throw new InvalidOperationException("Drop-ship quantity must be positive.");

        var ownership = new InventoryOwnershipEntity
        {
            TenantId = tenantId,
            DocumentNumber = documentNumber,
            MaterialCode = materialCode,
            Quantity = quantity,
            OwnerType = "CUSTOMER",
            OwnerCode = customerCode,
            LocationCode = locationCode,
            OwnershipType = "DROP_SHIP",
            Status = "Active"
        };
        _db.InventoryOwnerships.Add(ownership);
        await _db.SaveChangesAsync(ct);
        return ownership;
    }

    public async Task<InventoryOwnershipEntity> RecordConsignmentAsync(
        Guid tenantId, string documentNumber, string materialCode, decimal quantity, string ownerType,
        string ownerCode, string locationCode, CancellationToken ct = default)
    {
        if (quantity <= 0m)
            throw new InvalidOperationException("Consignment quantity must be positive.");

        var owner = ownerType.Trim().ToUpperInvariant();
        var ownership = new InventoryOwnershipEntity
        {
            TenantId = tenantId,
            DocumentNumber = documentNumber,
            MaterialCode = materialCode,
            Quantity = quantity,
            OwnerType = owner,
            OwnerCode = ownerCode,
            LocationCode = locationCode,
            OwnershipType = owner == "SUPPLIER" ? "CONSIGNMENT_IN" : "CONSIGNMENT_OUT",
            Status = "Active"
        };
        _db.InventoryOwnerships.Add(ownership);
        await _db.SaveChangesAsync(ct);
        return ownership;
    }

    public async Task<InventoryOwnershipEntity> TransferInventoryOwnershipAsync(
        Guid tenantId, Guid ownershipId, string newOwnerType, string newOwnerCode, decimal quantity, CancellationToken ct = default)
    {
        var source = await _db.InventoryOwnerships.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == ownershipId, ct)
            ?? throw new InvalidOperationException("Ownership record not found.");

        if (quantity <= 0m || quantity > source.Quantity)
            throw new InvalidOperationException($"Transfer quantity must be between 0 and {source.Quantity}.");

        source.Quantity -= quantity;
        if (source.Quantity <= 0m)
            source.Status = "Transferred";

        var target = new InventoryOwnershipEntity
        {
            TenantId = tenantId,
            DocumentNumber = source.DocumentNumber,
            MaterialCode = source.MaterialCode,
            BatchNumber = source.BatchNumber,
            Quantity = quantity,
            OwnerType = newOwnerType.Trim().ToUpperInvariant(),
            OwnerCode = newOwnerCode,
            LocationCode = source.LocationCode,
            OwnershipType = source.OwnershipType,
            Status = "Active"
        };
        _db.InventoryOwnerships.Add(target);
        await _db.SaveChangesAsync(ct);
        return target;
    }

    public async Task<ContractReleaseEntity> ReleaseFromContractAsync(
        Guid tenantId, Guid contractId, string releaseNumber, decimal amountOrQty, string releasedBy, CancellationToken ct = default)
    {
        var contract = await _db.ProcurementContracts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == contractId, ct)
            ?? throw new InvalidOperationException("Procurement contract not found.");

        if (!string.Equals(contract.Status, "Active", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Contract is not active (status: {contract.Status}).");

        if (contract.ValidTo.HasValue && contract.ValidTo.Value < DateTime.UtcNow)
            throw new InvalidOperationException($"Contract expired on {contract.ValidTo:yyyy-MM-dd}.");

        if (amountOrQty <= 0m)
            throw new InvalidOperationException("Release amount must be positive.");

        if (contract.ReleasedAmountOrQty + amountOrQty > contract.TargetAmountOrQty)
            throw new InvalidOperationException($"Release ceiling exceeded: target {contract.TargetAmountOrQty}, released {contract.ReleasedAmountOrQty}, requested {amountOrQty}.");

        contract.ReleasedAmountOrQty += amountOrQty;
        var release = new ContractReleaseEntity
        {
            TenantId = tenantId,
            ContractId = contractId,
            ReleaseNumber = releaseNumber,
            AmountOrQty = amountOrQty,
            ReleasedBy = releasedBy,
            Status = "Released"
        };
        _db.ContractReleases.Add(release);
        await _db.SaveChangesAsync(ct);
        return release;
    }

    public async Task<ProcurementBidEntity> AwardRfxWithSodAsync(
        Guid tenantId, Guid rfxId, string approvedBy, DateTime? asOfUtc = null, CancellationToken ct = default)
    {
        var rfx = await _db.ProcurementRfx.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == rfxId, ct)
            ?? throw new InvalidOperationException("RFx event not found.");

        var now = asOfUtc ?? DateTime.UtcNow;
        if (now < rfx.SubmissionDeadline)
            throw new InvalidOperationException($"RFx submission deadline {rfx.SubmissionDeadline:O} has not passed.");

        if (!string.IsNullOrWhiteSpace(rfx.CreatedBy) && string.Equals(rfx.CreatedBy, approvedBy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Segregation of duties violation: creator cannot approve their own RFx award.");

        var bids = await _db.ProcurementBids.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.RfxId == rfxId)
            .ToListAsync(ct);
        if (bids.Count == 0)
            throw new InvalidOperationException("No bids submitted for RFx.");

        var minPrice = bids.Min(b => b.UnitPrice);
        var minLead = Math.Max(1, bids.Min(b => b.LeadTimeDays));
        foreach (var b in bids)
        {
            var priceScore = b.UnitPrice > 0 ? (minPrice / b.UnitPrice) * 100m : 0m;
            var leadScore = b.LeadTimeDays > 0 ? ((decimal)minLead / b.LeadTimeDays) * 100m : 100m;
            b.CompositeScore = Math.Round(priceScore * 0.50m + b.QualityRating * 0.30m + leadScore * 0.20m, 2);
            b.IsAwarded = false;
        }

        var winner = bids.OrderByDescending(b => b.CompositeScore).First();
        winner.IsAwarded = true;
        rfx.Status = "Awarded";
        rfx.AwardedVendorCode = winner.VendorCode;
        await _db.SaveChangesAsync(ct);
        return winner;
    }

    public async Task<SubcontractComponentEntity> RecordSubcontractConsumptionAsync(
        Guid tenantId, string parentMaterialCode, string componentMaterialCode, string batchNumber,
        string supplierCode, string workOrderNumber, decimal quantityConsumed,
        string genealogyJson = "[]", CancellationToken ct = default)
    {
        if (quantityConsumed <= 0m)
            throw new InvalidOperationException("Consumed component quantity must be positive.");

        var record = new SubcontractComponentEntity
        {
            TenantId = tenantId,
            ParentMaterialCode = parentMaterialCode,
            ComponentMaterialCode = componentMaterialCode,
            BatchNumber = batchNumber,
            SupplierCode = supplierCode,
            WorkOrderNumber = workOrderNumber,
            QuantityConsumed = quantityConsumed,
            GenealogyJson = genealogyJson,
            Status = "Consumed"
        };
        _db.SubcontractComponents.Add(record);
        await _db.SaveChangesAsync(ct);
        return record;
    }

    public async Task<IReadOnlyList<SubcontractComponentEntity>> GetSubcontractGenealogyAsync(
        Guid tenantId, string parentMaterialCode, CancellationToken ct = default)
    {
        return await _db.SubcontractComponents.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.ParentMaterialCode == parentMaterialCode)
            .OrderBy(s => s.CreatedAt)
            .ToListAsync(ct);
    }

    private static (string? Value, decimal? Min, decimal? Max) ReadConstraint(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return (null, null, null);

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.String)
                return (root.GetString(), null, null);
            if (root.ValueKind != JsonValueKind.Object)
                return (null, null, null);

            string? value = root.TryGetProperty("value", out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;
            decimal? min = root.TryGetProperty("min", out var mn) && mn.TryGetDecimal(out var md) ? md : null;
            decimal? max = root.TryGetProperty("max", out var mx) && mx.TryGetDecimal(out var xd) ? xd : null;
            return (value, min, max);
        }
        catch (JsonException)
        {
            return (json, null, null);
        }
    }
}
