namespace YuktiraERP.Core.Dtos;

/// <summary>
/// One invoice line for the UBL document. When no lines are supplied the submission
/// service emits a single synthetic line derived from the net amount.
/// </summary>
public sealed record EInvoiceLineRequest(string Description, decimal Quantity, decimal UnitPrice);

/// <summary>
/// KSA (ZATCA Phase 2) e-invoice submission request. The service builds and persists the
/// UBL 2.1 document, a deterministic invoice hash, and a cryptographic envelope stamp,
/// then hands the signed envelope to the configured clearance client. A ZATCA-compliant
/// XAdES/CSID signature is supplied by that client (see docs/enterprise-readiness-*).
/// </summary>
public sealed record EInvoiceSubmissionRequest(
    string InvoiceNumber,
    string? CountryCode,
    string SellerName,
    string SellerTaxId,
    string? BuyerName,
    string? BuyerTaxId,
    string? Currency,
    decimal NetAmount,
    decimal TaxRate,
    bool Submit = true,
    IReadOnlyList<EInvoiceLineRequest>? Lines = null);

public sealed record EInvoiceSubmissionDto(
    Guid Id,
    string InvoiceNumber,
    string InvoiceUuid,
    string Standard,
    string Status,
    string Currency,
    decimal NetAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string QrBase64,
    string InvoiceHash,
    DateTime? SubmittedAtUtc,
    string UblHash = "",
    string CryptoStamp = "",
    string ClearanceStatus = "NOT_SUBMITTED",
    string AuthorityRef = "");

public sealed record EInvoiceSubmissionResult(
    bool Success,
    EInvoiceSubmissionDto? Submission,
    bool Replayed,
    string? Error);
