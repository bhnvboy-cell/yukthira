namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// FEFO batch determination (A5): allocates unrestricted stock batches by
/// earliest expiry first, splitting across batches until the required quantity
/// is covered. Batches without an expiry date come last.
/// </summary>
public interface IBatchDeterminationService
{
    Task<BatchDeterminationResult> DetermineFefoAsync(Guid tenantId, string materialCode, string plant,
        decimal requiredQuantity, CancellationToken ct = default);
}

public record BatchAllocation(string BatchNumber, decimal Quantity, DateTime? ExpiryDate, decimal UnitPrice);

public record BatchDeterminationResult(bool Fulfilled, decimal RequiredQuantity, decimal AllocatedQuantity,
    List<BatchAllocation> Allocations);
