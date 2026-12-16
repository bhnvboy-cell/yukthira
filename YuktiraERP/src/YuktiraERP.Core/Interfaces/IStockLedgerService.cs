namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Single write entry point for stock (H3). Every stock change is an append-only
/// movement; on-hand is derived, never a stored total. Balance projections are
/// updated in the same transaction as the movement for compatibility, and can be
/// reconciled against the movement ledger at any time.
/// </summary>
public interface IStockLedgerService
{
    /// <summary>
    /// Posts an append-only movement and updates the derived balance projection
    /// in one transaction. Idempotent on (TenantId, DocumentNumber, MovementNumber).
    /// </summary>
    Task<StockMovementResult> PostMovementAsync(StockMovementRequest request, CancellationToken ct = default);

    /// <summary>
    /// Posts a movement with an explicit signed quantity (legacy migration path).
    /// New code should use <see cref="PostMovementAsync"/> so the sign follows
    /// the movement-type convention.
    /// </summary>
    Task<StockMovementResult> PostMovementWithDeltaAsync(StockMovementRequest request, decimal signedQuantity,
        CancellationToken ct = default);

    /// <summary>
    /// On-hand quantity derived from movements (the authoritative source).
    /// </summary>
    Task<decimal> GetOnHandAsync(Guid tenantId, string materialCode, string plant = "",
        string storageLocation = "", string stockType = "Unrestricted", CancellationToken ct = default);

    /// <summary>
    /// Compares the balance projection against the movement ledger for a tenant.
    /// Returns per-material drift rows (empty when consistent).
    /// </summary>
    Task<StockReconciliation> ReconcileAsync(Guid tenantId, CancellationToken ct = default);
}

public class StockMovementRequest
{
    public Guid TenantId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string MovementType { get; set; } = "";
    /// <summary>Absolute quantity (direction comes from the movement type).</summary>
    public decimal Quantity { get; set; }
    public string UOM { get; set; } = "EA";
    public string Plant { get; set; } = "";
    public string StorageLocation { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string StockType { get; set; } = "Unrestricted";
    public decimal UnitPrice { get; set; }
    public string DocumentNumber { get; set; } = "";
    public string MovementNumber { get; set; } = "";
    public string Reference { get; set; } = "";
    public string PostedBy { get; set; } = "";
}

public record StockMovementResult(Guid MovementId, decimal SignedQuantity, decimal StockAfter, bool WasDuplicate);

public record StockDriftRow(string MaterialCode, decimal ProjectedQuantity, decimal LedgerQuantity);

public record StockReconciliation(bool IsConsistent, IReadOnlyList<StockDriftRow> Drift);
