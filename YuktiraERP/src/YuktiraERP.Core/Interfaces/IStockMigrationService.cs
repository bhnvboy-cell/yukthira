namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Stock ledger migration (H3/D1): seeds the append-only movement ledger from
/// existing balance projections so legacy stock can be switched over without
/// losing history. Idempotent per tenant/material.
/// </summary>
public interface IStockMigrationService
{
    Task<StockBackfillResult> BackfillFromBalancesAsync(Guid tenantId, string actor,
        CancellationToken ct = default);
}

public record StockBackfillResult(int MaterialsChecked, int BackfilledPositions, int SkippedPositions,
    decimal TotalQuantitySeeded, bool Reconciled, IReadOnlyList<StockDriftRow> Drift);
