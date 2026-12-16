using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class StockMigrationService : IStockMigrationService
{
    private readonly YuktiraDbContext _db;
    private readonly IStockLedgerService _ledger;

    public StockMigrationService(YuktiraDbContext db, IStockLedgerService ledger)
    {
        _db = db;
        _ledger = ledger;
    }

    public async Task<StockBackfillResult> BackfillFromBalancesAsync(Guid tenantId, string actor,
        CancellationToken ct = default)
    {
        var balances = await _db.StockBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId)
            .GroupBy(b => b.MaterialCode)
            .Select(g => new { MaterialCode = g.Key, Quantity = g.Sum(x => x.Quantity), Name = g.Max(x => x.MaterialName) })
            .ToListAsync(ct);

        var document = $"BACKFILL-{tenantId:N}";
        int backfilled = 0, skipped = 0;
        decimal seeded = 0m;

        foreach (var material in balances)
        {
            var already = await _db.StockMovements.AnyAsync(m =>
                m.TenantId == tenantId && m.DocumentNumber == document && m.MovementNumber == material.MaterialCode, ct);
            if (already) { skipped++; continue; }

            var ledgerQty = await _db.StockMovements.AsNoTracking()
                .Where(m => m.TenantId == tenantId && m.MaterialCode == material.MaterialCode && m.Status == "Posted")
                .Select(m => new { m.MovementType, m.Quantity })
                .ToListAsync(ct);
            var currentLedger = ledgerQty.Sum(m => StockLedgerService.SignedQuantity(m.MovementType, m.Quantity));

            var delta = material.Quantity - currentLedger;
            if (delta == 0) { skipped++; continue; }

            // Adjustment movement: 561 initial stock (receipt) / 562 reversal (issue).
            // Written to the ledger only; the balance projection already holds this quantity.
            _db.StockMovements.Add(new StockMovementEntity
            {
                TenantId = tenantId,
                DocumentNumber = document,
                MovementNumber = material.MaterialCode,
                MaterialCode = material.MaterialCode,
                MaterialName = material.Name,
                MovementType = delta > 0 ? "561" : "562",
                Quantity = Math.Abs(delta),
                StockBefore = currentLedger,
                StockAfter = material.Quantity,
                Reference = "Ledger backfill",
                Status = "Posted",
                UOM = "EA",
                PostedBy = actor,
                MovementDate = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            backfilled++;
            seeded += Math.Abs(delta);
        }

        var reconciliation = await _ledger.ReconcileAsync(tenantId, ct);
        return new StockBackfillResult(balances.Count, backfilled, skipped, seeded,
            reconciliation.IsConsistent, reconciliation.Drift);
    }
}
