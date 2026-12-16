namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Electronic signatures (X5) aligned with 21 CFR Part 11 / Annex 11:
/// re-authentication required, meaning and reason code captured, and a
/// tamper-evident SHA-256 payload hash stored insert-only.
/// </summary>
public interface IElectronicSignatureService
{
    /// <summary>
    /// Signs a document action. Throws <see cref="UnauthorizedAccessException"/>
    /// when the signer has not re-authenticated for this action.
    /// </summary>
    Task<ElectronicSignature> SignAsync(Guid tenantId, string documentType, string documentId,
        string signer, string meaning, string reasonCode, string payload, bool reauthenticated,
        CancellationToken ct = default);

    Task<List<ElectronicSignature>> GetSignaturesAsync(Guid tenantId, string documentType, string documentId,
        CancellationToken ct = default);
}

public record ElectronicSignature(Guid Id, string DocumentType, string DocumentId, string Signer,
    string Meaning, string ReasonCode, DateTime SignedAtUtc, string PayloadHash);
