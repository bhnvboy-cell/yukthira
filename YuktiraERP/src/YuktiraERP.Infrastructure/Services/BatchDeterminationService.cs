using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class BatchDeterminationService : IBatchDeterminationService
{
    private readonly YuktiraDbContext _db;

    public BatchDeterminationService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<BatchDeterminationResult> DetermineFefoAsync(Guid tenantId, string materialCode,
        string plant, decimal requiredQuantity, CancellationToken ct = default)
    {
        if (requiredQuantity <= 0)
            return new BatchDeterminationResult(true, requiredQuantity, 0m, new List<BatchAllocation>());

        var balancesQuery = _db.StockBalances.AsNoTracking()
            .Where(b => b.TenantId == tenantId &&
                        b.MaterialCode == materialCode &&
                        b.StockType == "Unrestricted" &&
                        b.Quantity > 0);
        if (!string.IsNullOrWhiteSpace(plant))
            balancesQuery = balancesQuery.Where(b => b.Plant == plant);

        var balances = await balancesQuery.ToListAsync(ct);
        if (balances.Count == 0)
            return new BatchDeterminationResult(false, requiredQuantity, 0m, new List<BatchAllocation>());

        var batchNumbers = balances.Select(b => b.BatchNumber).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
        var expiryByBatch = await _db.Batches.AsNoTracking()
            .Where(batch => batch.TenantId == tenantId && batchNumbers.Contains(batch.BatchNumber))
            .GroupBy(batch => batch.BatchNumber)
            .Select(g => new { BatchNumber = g.Key, Expiry = g.Min(x => x.ExpiryDate) })
            .ToDictionaryAsync(x => x.BatchNumber, x => x.Expiry, ct);

        var ordered = balances
            .OrderBy(b => expiryByBatch.TryGetValue(b.BatchNumber, out var exp) && exp.HasValue ? exp.Value : DateTime.MaxValue)
            .ThenBy(b => b.BatchNumber)
            .ThenBy(b => b.Id);

        var allocations = new List<BatchAllocation>();
        var remaining = requiredQuantity;
        foreach (var balance in ordered)
        {
            if (remaining <= 0) break;
            var take = Math.Min(balance.Quantity, remaining);
            if (take <= 0) continue;

            expiryByBatch.TryGetValue(balance.BatchNumber, out var expiry);
            allocations.Add(new BatchAllocation(balance.BatchNumber, take, expiry, balance.UnitPrice));
            remaining -= take;
        }

        var allocated = requiredQuantity - remaining;
        return new BatchDeterminationResult(remaining <= 0, requiredQuantity, allocated, allocations);
    }
}
