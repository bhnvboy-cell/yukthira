using YuktiraERP.Core.Dtos;

namespace YuktiraERP.Core.Interfaces;

public interface IEInvoiceSubmissionService
{
    Task<EInvoiceSubmissionResult> SubmitAsync(
        Guid tenantId,
        EInvoiceSubmissionRequest request,
        CancellationToken ct = default);

    Task<EInvoiceSubmissionDto?> GetAsync(
        Guid tenantId,
        string invoiceNumber,
        CancellationToken ct = default);

    Task<EInvoiceSubmissionResult> TransitionAsync(
        Guid tenantId,
        string invoiceNumber,
        string status,
        string? responseJson = null,
        CancellationToken ct = default);
}
