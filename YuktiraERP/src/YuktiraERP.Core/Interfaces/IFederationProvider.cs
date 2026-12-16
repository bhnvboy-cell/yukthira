namespace YuktiraERP.Core.Interfaces;

public sealed record OidcValidationRequest(
    Guid TenantId,
    string IdToken,
    string ExpectedIssuer,
    string ExpectedAudience,
    string SigningPublicKeyPemOrSecret,
    string? ExpectedNonce = null,
    TimeSpan? ClockSkew = null);

public sealed record SamlValidationRequest(
    Guid TenantId,
    string SamlAssertionBase64OrXml,
    string ExpectedIssuer,
    string ExpectedAudience,
    string ExpectedRecipient,
    string SigningCertificatePem,
    TimeSpan? ClockSkew = null);

public sealed record LdapsConnectionPolicy(
    string DirectoryUri,
    bool ValidateServerCertificate = true,
    bool ValidateHostname = true);

public sealed record FederationValidationResult(
    bool IsValid,
    string? ErrorCode,
    string? ErrorMessage,
    string? ExternalSubject,
    string? Email,
    string? Issuer,
    string? AssertionOrTokenId,
    IReadOnlyList<string> Groups);

/// <summary>
/// Local fail-closed federation validator for OIDC ID tokens, SAML 2.0 assertions, and outbound LDAPS policies.
/// Enforces cryptographic signature, issuer, audience, recipient, clock-skew, and single-use replay checks.
/// </summary>
public interface IFederationProvider
{
    Task<FederationValidationResult> ValidateOidcTokenAsync(OidcValidationRequest request, CancellationToken ct = default);
    Task<FederationValidationResult> ValidateSamlAssertionAsync(SamlValidationRequest request, CancellationToken ct = default);
    FederationValidationResult ValidateLdapsPolicy(LdapsConnectionPolicy policy);
}
