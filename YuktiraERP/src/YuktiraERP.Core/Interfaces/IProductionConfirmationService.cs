namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Production confirmation with backflush (A5, linkage matrix: confirmation →
/// component consumption (261) + product receipt (101) + production cost
/// journal, all in ONE transaction). Idempotent on the confirmation number.
/// </summary>
public interface IProductionConfirmationService
{
    Task<ConfirmationResult> PostConfirmationAsync(Guid tenantId, Guid productionOrderId,
        decimal yieldQuantity, decimal scrapQuantity, string actor, string? confirmationNumber = null,
        CancellationToken ct = default);
}

public record ConfirmationResult(bool Success, bool WasDuplicate, string ConfirmationNumber,
    decimal ComponentsConsumed, decimal ProductReceived, string JournalDocument, List<string> Messages);
