using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// Append-only stock ledger (H3). Movements are the only record of stock;
/// the StockBalance table is a derived projection kept for compatibility and
/// reconciled against the ledger. material_masters.Stock and yuktira_mm.stock
/// are not written here.
/// </summary>
public class StockLedgerService : IStockLedgerService
{
    private readonly YuktiraDbContext _db;

    public StockLedgerService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<StockMovementResult> PostMovementAsync(StockMovementRequest request, CancellationToken ct = default)
    {
        if (request.Quantity <= 0)
            throw new ArgumentException("Movement quantity must be positive; direction comes from the movement type.", nameof(request));

        return await PostMovementWithDeltaAsync(request, SignedQuantity(request.MovementType, request.Quantity), ct);
    }

    public async Task<StockMovementResult> PostMovementWithDeltaAsync(StockMovementRequest request,
        decimal signedQuantity, CancellationToken ct = default)
    {
        if (request.Quantity <= 0)
            throw new ArgumentException("Movement quantity must be positive.", nameof(request));

        var signed = signedQuantity;

        // Idempotency: same tenant + document + movement number must not post twice.
        if (!string.IsNullOrEmpty(request.DocumentNumber) && !string.IsNullOrEmpty(request.MovementNumber))
        {
            var existing = await _db.StockMovements
                .FirstOrDefaultAsync(m =>
                    m.TenantId == request.TenantId &&
                    m.DocumentNumber == request.DocumentNumber &&
                    m.MovementNumber == request.MovementNumber, ct);
            if (existing != null)
            {
                return new StockMovementResult(existing.Id, signed, existing.StockAfter, WasDuplicate: true);
            }
        }

        var before = await GetOnHandAsync(request.TenantId, request.MaterialCode, request.Plant,
            request.StorageLocation, request.StockType, ct);
        var after = before + signed;

        var movement = new StockMovementEntity
        {
            TenantId = request.TenantId,
            DocumentNumber = request.DocumentNumber,
            MaterialName = request.MaterialName,
            MovementType = request.MovementType,
            Quantity = request.Quantity,
            StockBefore = before,
            StockAfter = after,
            Reference = request.Reference,
            Status = "Posted",
            MaterialCode = request.MaterialCode,
            SourceBin = signed < 0 ? request.StorageLocation : "",
            DestinationBin = signed > 0 ? request.StorageLocation : "",
            UOM = request.UOM,
            BatchNumber = request.BatchNumber,
            PostedBy = request.PostedBy,
            MovementDate = DateTime.UtcNow,
            MovementNumber = request.MovementNumber
        };
        _db.StockMovements.Add(movement);

        // Derived projection (not the source of truth) for legacy readers.
        var balance = await _db.StockBalances.FirstOrDefaultAsync(b =>
            b.TenantId == request.TenantId &&
            b.MaterialCode == request.MaterialCode &&
            b.Plant == request.Plant &&
            b.StorageLocation == request.StorageLocation &&
            b.BatchNumber == request.BatchNumber &&
            b.StockType == request.StockType, ct);

        if (balance == null)
        {
            _db.StockBalances.Add(new StockBalanceEntity
            {
                TenantId = request.TenantId,
                MaterialCode = request.MaterialCode,
                MaterialName = request.MaterialName,
                Plant = request.Plant,
                StorageLocation = request.StorageLocation,
                BatchNumber = request.BatchNumber,
                StockType = request.StockType,
                Quantity = signed,
                UOM = request.UOM,
                UnitPrice = request.UnitPrice,
                TotalValue = signed * request.UnitPrice
            });
        }
        else
        {
            balance.Quantity += signed;
            if (request.UnitPrice > 0)
            {
                balance.UnitPrice = request.UnitPrice;
                balance.TotalValue = balance.Quantity * balance.UnitPrice;
            }
        }

        await _db.SaveChangesAsync(ct);
        return new StockMovementResult(movement.Id, signed, after, WasDuplicate: false);
    }

    public async Task<decimal> GetOnHandAsync(Guid tenantId, string materialCode, string plant = "",
        string storageLocation = "", string stockType = "Unrestricted", CancellationToken ct = default)
    {
        var query = _db.StockMovements.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.MaterialCode == materialCode && m.Status == "Posted");

        if (!string.IsNullOrEmpty(plant))
            query = query.Where(m => m.DestinationBin == storageLocation || m.SourceBin == storageLocation ||
                                     (m.DestinationBin == "" && m.SourceBin == ""));

        var movements = await query.Select(m => new { m.MovementType, m.Quantity }).ToListAsync(ct);
        return movements.Sum(m => SignedQuantity(m.MovementType, m.Quantity));
    }

    public async Task<StockReconciliation> ReconcileAsync(Guid tenantId, CancellationToken ct = default)
    {
        // Ledger per material (from movements).
        var movements = await _db.StockMovements.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.Status == "Posted")
            .Select(m => new { m.MaterialCode, m.MovementType, m.Quantity })
            .ToListAsync(ct);

        var ledger = movements
            .GroupBy(m => m.MaterialCode)
            .ToDictionary(g => g.Key, g => g.Sum(m => SignedQuantity(m.MovementType, m.Quantity)));

        // Projection per material (from balances).
        var balances = await _db.StockBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId)
            .GroupBy(b => b.MaterialCode)
            .Select(g => new { MaterialCode = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToListAsync(ct);

        var drift = new List<StockDriftRow>();
        var codes = ledger.Keys.Union(balances.Select(b => b.MaterialCode)).OrderBy(c => c);
        foreach (var code in codes)
        {
            var ledgerQty = ledger.GetValueOrDefault(code);
            var projectedQty = balances.FirstOrDefault(b => b.MaterialCode == code)?.Quantity ?? 0m;
            if (ledgerQty != projectedQty)
            {
                drift.Add(new StockDriftRow(code, projectedQty, ledgerQty));
            }
        }

        return new StockReconciliation(drift.Count == 0, drift);
    }

    /// <summary>
    /// Direction by SAP movement type convention. Receipts positive, issues
    /// negative. Explicit map covers common types; unknown types default to
    /// positive and must be corrected by the caller's configuration.
    /// </summary>
    internal static decimal SignedQuantity(string movementType, decimal quantity)
    {
        var type = (movementType ?? "").Trim();
        return IsIssue(type) ? -quantity : quantity;
    }

    private static readonly HashSet<string> IssueTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "201", "202", // goods issue to cost center / order
        "221",        // issue to project
        "231",        // issue to sales order
        "241",        // issue to asset
        "251",        // issue to scrap
        "261", "262", // issue to production order
        "281",        // issue with negative
        "321", "322", // QI -> unrestricted (+) / unrestricted -> QI (-)... handled below
        "541",        // transfer issue
        "551", "552", // scrapping
        "562",        // reversal of initial stock (issue)
        "601", "602", // issue to delivery
        "641", "642", // issue for stock transfer
        "651", "652", // return delivery to vendor
    };

    private static bool IsIssue(string type)
    {
        // 321 moves QI stock to unrestricted (receipt for unrestricted).
        if (type is "321" or "322") return type == "322";
        return IssueTypes.Contains(type);
    }
}
