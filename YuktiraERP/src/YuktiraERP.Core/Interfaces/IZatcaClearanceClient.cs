namespace YuktiraERP.Core.Interfaces;

public sealed record ZatcaClearanceRequest(
    string InvoiceNumber,
    string InvoiceUuid,
    string SellerTaxId,
    string UblXml,
    string UblHash,
    string CryptoStamp);

public sealed record ZatcaClearanceResult(
    bool Cleared,
    string Status,
    string AuthorityRef,
    string ResponseJson);

/// <summary>
/// Clears a cryptographically stamped UBL document with ZATCA. Implementations supply the
/// CSID authentication / XAdES signature required by the authority; the default in-process
/// implementation is a deterministic simulator for local and test environments.
/// </summary>
public interface IZatcaClearanceClient
{
    Task<ZatcaClearanceResult> ClearAsync(ZatcaClearanceRequest request, CancellationToken ct = default);
}

/// <summary>
/// Produces the envelope cryptographic stamp bound to a UBL document hash. This is an
/// integrity stamp over the submission envelope; the authority-issued CSID signature is
/// applied by <see cref="IZatcaClearanceClient"/>.
/// </summary>
public interface IZatcaCryptoStamp
{
    string KeyId { get; }

    string Stamp(string ublHash);
}
