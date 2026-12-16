namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Create-with-reference (E4): copies items and quantities from a predecessor
/// document, tracks open quantities and writes common.document_references.
/// </summary>
public interface ICreateWithReferenceService
{
    /// <summary>Creates a goods receipt for the open items of a purchase order.</summary>
    Task<CreateWithReferenceResult> CreateGoodsReceiptFromPoAsync(Guid tenantId, Guid purchaseOrderId,
        string actor, CancellationToken ct = default);

    /// <summary>Creates a purchase order from the items of a purchase requisition.</summary>
    Task<CreateWithReferenceResult> CreatePurchaseOrderFromPrAsync(Guid tenantId, Guid purchaseRequisitionId,
        string actor, CancellationToken ct = default);
}

public record CreateWithReferenceResult(bool Success, string NewDocumentNumber, List<string> Messages);
