using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// MM-owned consumer: moves stock out of QUALITY_INSPECTION into the
/// unrestricted / blocked / scrap buckets and refreshes the batch SLED/BBD.
/// </summary>
public class MmStockCommandService : IMmStockCommandService
{
    private readonly YuktiraDbContext _db;

    public MmStockCommandService(YuktiraDbContext db) => _db = db;

    public async Task ApplyUsageDecisionAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default)
    {
        var document = QmDocumentKey(evt.LotId);
        var alreadyApplied = await _db.BatchMovements
            .IgnoreQueryFilters()
            .AnyAsync(m => m.DocumentNumber == document && m.MovementType.StartsWith("QM-UD"), ct);
        if (alreadyApplied) return;

        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == evt.LotId, ct);

        var tenantId = lot?.TenantId ?? await ResolveTenantIdAsync(evt, ct);
        var materialName = lot?.MaterialName ?? evt.MaterialCode;
        var uom = lot?.BaseUOM ?? "EA";
        var unitPrice = await ResolveUnitPriceAsync(tenantId, evt, ct);
        var batch = await _db.Batches
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.BatchNumber == evt.BatchNo, ct);

        var moves = new List<(string StockType, decimal Quantity, string MovementType)>
        {
            ("Unrestricted", evt.UnrestrictedQty, "QM-UD-UNRESTRICTED"),
            ("Blocked", evt.BlockedQty, "QM-UD-BLOCKED"),
            ("Scrapped", evt.ScrapQty, "QM-UD-SCRAP")
        };

        foreach (var move in moves.Where(m => m.Quantity > 0))
        {
            await AddToBucketAsync(tenantId, evt, materialName, uom, unitPrice, "QualityInspection", -move.Quantity, ct);
            await AddToBucketAsync(tenantId, evt, materialName, uom, unitPrice, move.StockType, move.Quantity, ct);

            _db.BatchMovements.Add(new BatchMovementEntity
            {
                TenantId = tenantId,
                BatchId = batch?.Id ?? Guid.Empty,
                BatchNumber = evt.BatchNo,
                MovementType = move.MovementType,
                Quantity = move.Quantity,
                FromLocation = "QUALITY_INSPECTION",
                ToLocation = move.StockType.ToUpperInvariant(),
                DocumentNumber = document,
                MovementDate = DateTime.UtcNow,
                UserName = "QM",
                Notes = $"Usage decision {evt.UdCode} for lot {evt.LotNumber}"
            });
        }

        if (batch != null && evt.SledBbdDate.HasValue)
        {
            batch.ExpiryDate = evt.SledBbdDate;
            batch.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
    }

    private static string QmDocumentKey(Guid lotId) => $"QM-UD-{lotId:N}";

    private async Task<Guid> ResolveTenantIdAsync(UsageDecisionPostedEvent evt, CancellationToken ct)
    {
        var tenantId = await _db.InspectionLots
            .IgnoreQueryFilters()
            .Where(l => l.Id == evt.LotId)
            .Select(l => l.TenantId)
            .FirstOrDefaultAsync(ct);
        return tenantId;
    }

    private async Task<decimal> ResolveUnitPriceAsync(Guid tenantId, UsageDecisionPostedEvent evt, CancellationToken ct)
    {
        if (evt.UnitCost > 0) return evt.UnitCost;

        return await _db.StockBalances
            .IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId
                && s.MaterialCode == evt.MaterialCode
                && s.BatchNumber == evt.BatchNo
                && s.Plant == evt.PlantCode
                && s.StockType == "QualityInspection")
            .Select(s => s.UnitPrice)
            .FirstOrDefaultAsync(ct);
    }

    private async Task AddToBucketAsync(
        Guid tenantId,
        UsageDecisionPostedEvent evt,
        string materialName,
        string uom,
        decimal unitPrice,
        string stockType,
        decimal delta,
        CancellationToken ct)
    {
        var balance = await _db.StockBalances
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId
                && s.MaterialCode == evt.MaterialCode
                && s.Plant == evt.PlantCode
                && s.BatchNumber == evt.BatchNo
                && s.StockType == stockType, ct);

        if (balance == null)
        {
            balance = new StockBalanceEntity
            {
                TenantId = tenantId,
                MaterialCode = evt.MaterialCode,
                MaterialName = materialName,
                Plant = evt.PlantCode,
                BatchNumber = evt.BatchNo,
                StockType = stockType,
                UOM = uom,
                UnitPrice = unitPrice
            };
            _db.StockBalances.Add(balance);
        }

        if (balance.UnitPrice == 0 && unitPrice > 0) balance.UnitPrice = unitPrice;
        balance.Quantity = Math.Max(0, balance.Quantity + delta);
        balance.TotalValue = Math.Round(balance.Quantity * balance.UnitPrice, 2);
        balance.UpdatedAt = DateTime.UtcNow;
    }
}

/// <summary>
/// FI-owned consumer: posts balanced double-entry journals for scrap write-off
/// and quality appraisal cost allocation.
/// </summary>
public class FiQualityPostingService : IFiPostingService
{
    private const string ScrapExpenseAccount = "590000";
    private const string InventoryAccount = "140000";
    private const string AppraisalExpenseAccount = "591000";
    private const string CostCenterAllocationAccount = "610000";

    private readonly YuktiraDbContext _db;

    public FiQualityPostingService(YuktiraDbContext db) => _db = db;

    public async Task PostUsageDecisionCostsAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default)
    {
        var tenantId = await ResolveTenantIdAsync(evt, ct);
        var reference = $"QM-UD-{evt.LotId:N}";
        var alreadyPosted = await _db.GeneralLedgerEntries
            .IgnoreQueryFilters()
            .AnyAsync(g => g.Reference == reference, ct);
        if (alreadyPosted) return;

        var period = DateTime.UtcNow.ToString("yyyy-MM");
        var document = $"QM-UD-{evt.LotNumber}";
        var scrapValue = Math.Round(evt.ScrapQty * evt.UnitCost, 2);

        if (scrapValue > 0)
        {
            AddLine(tenantId, document, ScrapExpenseAccount, "Cost of Quality / Scrap Expense",
                debit: scrapValue, credit: 0, reference, period,
                $"Scrap write-off for lot {evt.LotNumber}");
            AddLine(tenantId, document, InventoryAccount, "Inventory Asset",
                debit: 0, credit: scrapValue, reference, period,
                $"Scrap inventory reduction for lot {evt.LotNumber}");
        }

        var appraisalValue = Math.Round((evt.TestCount * 5m) + (evt.InspectionHours * 50m), 2);
        if (appraisalValue > 0)
        {
            AddLine(tenantId, $"QM-COST-{evt.LotNumber}", AppraisalExpenseAccount, "Quality Appraisal Cost",
                debit: appraisalValue, credit: 0, reference, period,
                $"Appraisal cost for lot {evt.LotNumber} ({evt.TestCount} tests)");
            AddLine(tenantId, $"QM-COST-{evt.LotNumber}", CostCenterAllocationAccount, "Cost Center Allocation",
                debit: 0, credit: appraisalValue, reference, period,
                $"Internal activity allocation to {evt.CostCenter}");
        }

        await _db.SaveChangesAsync(ct);
    }

    private void AddLine(
        Guid tenantId,
        string document,
        string accountCode,
        string accountName,
        decimal debit,
        decimal credit,
        string reference,
        string period,
        string description)
    {
        _db.GeneralLedgerEntries.Add(new GeneralLedgerEntryEntity
        {
            TenantId = tenantId,
            DocumentNumber = document,
            EntryDate = DateTime.UtcNow,
            AccountCode = accountCode,
            AccountName = accountName,
            Debit = debit,
            Credit = credit,
            Reference = reference,
            Description = description,
            Period = period,
            IsPosted = true
        });
    }

    private async Task<Guid> ResolveTenantIdAsync(UsageDecisionPostedEvent evt, CancellationToken ct)
        => await _db.InspectionLots
            .IgnoreQueryFilters()
            .Where(l => l.Id == evt.LotId)
            .Select(l => l.TenantId)
            .FirstOrDefaultAsync(ct);
}

/// <summary>
/// PP-owned consumer: flags a production order when QM rejects an in-process
/// characteristic.
/// </summary>
public class PpQualityHoldService : IPpQualityHoldService
{
    private readonly YuktiraDbContext _db;

    public PpQualityHoldService(YuktiraDbContext db) => _db = db;

    public async Task ApplyQualityHoldAsync(Guid? productionOrderId, string orderNumber, string reason, CancellationToken ct = default)
    {
        ProductionOrderEntity? order = null;

        if (productionOrderId.HasValue)
        {
            order = await _db.ProductionOrders
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(o => o.Id == productionOrderId.Value, ct);
        }

        if (order == null && !string.IsNullOrWhiteSpace(orderNumber))
        {
            order = await _db.ProductionOrders
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber, ct);
        }

        if (order == null) return;

        order.QualityHold = true;
        order.QualityHoldReason = reason;
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// PM-owned calibration guard (ALCOA+): instruments must be calibrated and
/// not overdue before results can be recorded.
/// </summary>
public class PmCalibrationContract : IPmCalibrationContract
{
    private readonly YuktiraDbContext _db;

    public PmCalibrationContract(YuktiraDbContext db) => _db = db;

    public async Task<bool> IsEquipmentValidAsync(string equipmentId, DateTime asOfUtc, CancellationToken ct = default)
    {
        var status = await GetStatusAsync(equipmentId, asOfUtc, ct);
        return status?.IsValid == true;
    }

    public async Task<CalibrationStatusView?> GetStatusAsync(string equipmentId, DateTime asOfUtc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(equipmentId)) return null;

        EquipmentEntity? equipment = null;
        if (Guid.TryParse(equipmentId, out var id))
        {
            equipment = await _db.Equipments.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id, ct);
        }

        equipment ??= await _db.Equipments
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.EquipmentCode == equipmentId, ct);

        if (equipment == null)
        {
            return new CalibrationStatusView
            {
                EquipmentId = equipmentId,
                Status = "UNKNOWN",
                IsValid = false
            };
        }

        var valid = string.Equals(equipment.CalibrationStatus, "CALIBRATED", StringComparison.OrdinalIgnoreCase)
            && (equipment.NextCalibrationDue == null || equipment.NextCalibrationDue >= asOfUtc);

        return new CalibrationStatusView
        {
            EquipmentId = equipment.EquipmentCode,
            Status = valid ? "CALIBRATED" : "OUT_OF_CALIBRATION",
            LastCalibratedAt = equipment.LastCalibratedAt,
            NextCalibrationDue = equipment.NextCalibrationDue,
            IsValid = valid
        };
    }
}

/// <summary>
/// Rolling vendor quality rating exposed to MM for PO blocking/warning.
/// </summary>
public class QmVendorRatingService : IQmVendorRatingContract
{
    private readonly YuktiraDbContext _db;

    public QmVendorRatingService(YuktiraDbContext db) => _db = db;

    public async Task<QmVendorRatingView?> GetVendorRatingAsync(Guid vendorId, Guid tenantId, CancellationToken ct = default)
    {
        var rating = await _db.QmVendorRatings
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.VendorId == vendorId, ct);

        if (rating == null) return null;

        return new QmVendorRatingView
        {
            VendorId = rating.VendorId,
            Rating = rating.Rating,
            Inspections = rating.Inspections,
            Rejections = rating.Rejections,
            LastUpdatedAtUtc = rating.LastUpdatedAtUtc,
            Recommendation = Recommendation(rating.Rating)
        };
    }

    public async Task ApplyInspectionOutcomeAsync(Guid vendorId, Guid tenantId, bool accepted, decimal qualityScore, CancellationToken ct = default)
    {
        var rating = await _db.QmVendorRatings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.VendorId == vendorId, ct);

        if (rating == null)
        {
            rating = new QmVendorRatingEntity { TenantId = tenantId, VendorId = vendorId };
            _db.QmVendorRatings.Add(rating);
        }

        rating.Inspections++;
        if (!accepted) rating.Rejections++;
        var successCount = rating.Inspections - rating.Rejections;
        var rolling = rating.Inspections == 0 ? 100m : (successCount * 100m) / rating.Inspections;
        var blended = ((rolling * 0.7m) + (Math.Clamp(qualityScore, 0m, 100m) * 0.3m));
        rating.Rating = Math.Round(Math.Clamp(blended, 0m, 100m), 2);
        rating.LastUpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
    }

    internal static string Recommendation(decimal rating) => rating switch
    {
        >= 85m => "APPROVED",
        >= 60m => "WATCH",
        _ => "BLOCK"
    };
}
