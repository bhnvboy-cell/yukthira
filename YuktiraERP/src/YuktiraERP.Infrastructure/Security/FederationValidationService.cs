using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.IdentityModel.Tokens;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Security;

/// <summary>
/// Local fail-closed federation validation for OIDC (RS256/ES256/HS256), SAML 2.0 XML assertions,
/// and outbound LDAPS connection policies. Rejects invalid signatures, issuer/audience/recipient mismatches,
/// expired or future-dated assertions, and replayed token/assertion identifiers.
/// </summary>
public sealed class FederationValidationService : IFederationProvider
{
    private static readonly TimeSpan DefaultClockSkew = TimeSpan.FromMinutes(2);
    private readonly ConcurrentDictionary<string, DateTime> _seenReplayKeys = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _utcNow;

    public FederationValidationService(Func<DateTime>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public Task<FederationValidationResult> ValidateOidcTokenAsync(OidcValidationRequest request, CancellationToken ct = default)
    {
        if (request.TenantId == Guid.Empty)
            return Task.FromResult(Fail("INVALID_TENANT", "TenantId is required."));
        if (string.IsNullOrWhiteSpace(request.IdToken))
            return Task.FromResult(Fail("MISSING_TOKEN", "OIDC ID token is required."));
        if (string.IsNullOrWhiteSpace(request.ExpectedIssuer) || string.IsNullOrWhiteSpace(request.ExpectedAudience))
            return Task.FromResult(Fail("INVALID_CONFIG", "Expected issuer and audience are required."));
        if (string.IsNullOrWhiteSpace(request.SigningPublicKeyPemOrSecret))
            return Task.FromResult(Fail("MISSING_KEY", "Signing key or certificate is required."));

        SecurityKey signingKey;
        try
        {
            signingKey = ParseSigningKey(request.SigningPublicKeyPemOrSecret);
        }
        catch (Exception ex)
        {
            return Task.FromResult(Fail("INVALID_KEY", $"Signing key could not be loaded: {ex.Message}"));
        }

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var skew = request.ClockSkew ?? DefaultClockSkew;
        var now = _utcNow();
        var parameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = true,
            ValidIssuer = request.ExpectedIssuer,
            ValidateAudience = true,
            ValidAudience = request.ExpectedAudience,
            ValidateLifetime = true,
            ClockSkew = skew,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                if (expires is null || expires.Value.ToUniversalTime() + skew < now) return false;
                if (notBefore is not null && notBefore.Value.ToUniversalTime() - skew > now) return false;
                return true;
            }
        };

        try
        {
            var principal = handler.ValidateToken(request.IdToken, parameters, out var validatedToken);
            if (validatedToken is not JwtSecurityToken jwt)
                return Task.FromResult(Fail("INVALID_TOKEN", "Validated token is not a JWT."));

            if (!string.IsNullOrWhiteSpace(request.ExpectedNonce))
            {
                var tokenNonce = jwt.Claims.FirstOrDefault(c => c.Type == "nonce")?.Value;
                if (!string.Equals(tokenNonce, request.ExpectedNonce, StringComparison.Ordinal))
                    return Task.FromResult(Fail("NONCE_MISMATCH", "OIDC nonce mismatch."));
            }

            var sub = principal.FindFirst("sub")?.Value;
            if (string.IsNullOrWhiteSpace(sub))
                return Task.FromResult(Fail("MISSING_SUBJECT", "OIDC token missing 'sub' claim."));

            var jti = jwt.Id;
            var replayToken = string.IsNullOrWhiteSpace(jti)
                ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.IdToken)))
                : jti;
            var replayKey = $"oidc:{request.TenantId:N}:{request.ExpectedIssuer}:{replayToken}";
            var expiryUtc = jwt.ValidTo == DateTime.MinValue ? now.AddHours(1) : jwt.ValidTo.ToUniversalTime().Add(skew);
            if (!TryRecordReplayKey(replayKey, expiryUtc, now))
                return Task.FromResult(Fail("TOKEN_REPLAY", "OIDC token has already been consumed."));

            var email = principal.FindFirst("email")?.Value;
            var groups = principal.FindAll("groups").Select(c => c.Value)
                .Concat(principal.FindAll("roles").Select(c => c.Value))
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Task.FromResult(new FederationValidationResult(
                true, null, null, sub, email, jwt.Issuer, replayToken, groups));
        }
        catch (SecurityTokenExpiredException)
        {
            return Task.FromResult(Fail("TOKEN_EXPIRED", "OIDC token has expired."));
        }
        catch (SecurityTokenInvalidLifetimeException)
        {
            return Task.FromResult(Fail("TOKEN_EXPIRED", "OIDC token lifetime is invalid or expired."));
        }
        catch (SecurityTokenInvalidIssuerException)
        {
            return Task.FromResult(Fail("ISSUER_MISMATCH", "OIDC token issuer does not match expected issuer."));
        }
        catch (SecurityTokenInvalidAudienceException)
        {
            return Task.FromResult(Fail("AUDIENCE_MISMATCH", "OIDC token audience does not match expected audience."));
        }
        catch (SecurityTokenInvalidSignatureException)
        {
            return Task.FromResult(Fail("INVALID_SIGNATURE", "OIDC token signature validation failed."));
        }
        catch (SecurityTokenException ex)
        {
            return Task.FromResult(Fail("TOKEN_INVALID", ex.Message));
        }
    }

    public Task<FederationValidationResult> ValidateSamlAssertionAsync(SamlValidationRequest request, CancellationToken ct = default)
    {
        if (request.TenantId == Guid.Empty)
            return Task.FromResult(Fail("INVALID_TENANT", "TenantId is required."));
        if (string.IsNullOrWhiteSpace(request.SamlAssertionBase64OrXml))
            return Task.FromResult(Fail("MISSING_ASSERTION", "SAML assertion is required."));
        if (string.IsNullOrWhiteSpace(request.SigningCertificatePem))
            return Task.FromResult(Fail("MISSING_CERT", "SAML signing certificate is required."));

        string xml;
        try
        {
            var trimmed = request.SamlAssertionBase64OrXml.Trim();
            xml = trimmed.StartsWith('<')
                ? trimmed
                : Encoding.UTF8.GetString(Convert.FromBase64String(trimmed));
        }
        catch (FormatException)
        {
            return Task.FromResult(Fail("MALFORMED_ASSERTION", "SAML assertion is not valid XML or Base64."));
        }

        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            return Task.FromResult(Fail("MALFORMED_XML", $"Invalid SAML XML: {ex.Message}"));
        }

        var assertion = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Assertion");
        if (assertion is null)
            return Task.FromResult(Fail("MISSING_ASSERTION_ELEMENT", "SAML <Assertion> element not found."));

        var assertionId = assertion.Attribute("ID")?.Value;
        if (string.IsNullOrWhiteSpace(assertionId))
            return Task.FromResult(Fail("MISSING_ASSERTION_ID", "SAML assertion missing required ID attribute."));

        var signatureEl = assertion.Elements().FirstOrDefault(e => e.Name.LocalName == "Signature");
        var sigValueText = signatureEl?.Descendants().FirstOrDefault(e => e.Name.LocalName == "SignatureValue")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(sigValueText))
            return Task.FromResult(Fail("UNSIGNED_ASSERTION", "SAML assertion must be cryptographically signed."));

        if (!VerifySamlAssertionSignature(assertion, signatureEl!, sigValueText, request.SigningCertificatePem))
            return Task.FromResult(Fail("INVALID_SIGNATURE", "SAML assertion signature verification failed."));

        var issuer = assertion.Elements().FirstOrDefault(e => e.Name.LocalName == "Issuer")?.Value?.Trim();
        if (!string.Equals(issuer, request.ExpectedIssuer, StringComparison.Ordinal))
            return Task.FromResult(Fail("ISSUER_MISMATCH", $"SAML issuer '{issuer}' does not match expected '{request.ExpectedIssuer}'."));

        var conditions = assertion.Elements().FirstOrDefault(e => e.Name.LocalName == "Conditions");
        var audiences = conditions?.Descendants()
            .Where(e => e.Name.LocalName == "Audience")
            .Select(e => e.Value.Trim())
            .ToList() ?? new List<string>();
        if (!audiences.Contains(request.ExpectedAudience, StringComparer.Ordinal))
            return Task.FromResult(Fail("AUDIENCE_MISMATCH", "SAML assertion audience does not match expected audience."));

        var recipient = assertion.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "SubjectConfirmationData")?
            .Attribute("Recipient")?.Value?.Trim();
        if (!string.Equals(recipient, request.ExpectedRecipient, StringComparison.Ordinal))
            return Task.FromResult(Fail("RECIPIENT_MISMATCH", "SAML SubjectConfirmationData Recipient mismatch."));

        var now = _utcNow();
        var skew = request.ClockSkew ?? DefaultClockSkew;
        var notBeforeAttr = conditions?.Attribute("NotBefore")?.Value;
        var notOnOrAfterAttr = conditions?.Attribute("NotOnOrAfter")?.Value;
        if (!DateTime.TryParse(notOnOrAfterAttr, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var notOnOrAfter))
            return Task.FromResult(Fail("MISSING_EXPIRY", "SAML Conditions/@NotOnOrAfter is required."));
        if (now > notOnOrAfter + skew)
            return Task.FromResult(Fail("ASSERTION_EXPIRED", "SAML assertion has expired."));
        if (DateTime.TryParse(notBeforeAttr, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var notBefore)
            && now + skew < notBefore)
        {
            return Task.FromResult(Fail("ASSERTION_NOT_YET_VALID", "SAML assertion is not yet valid."));
        }

        var replayKey = $"saml:{request.TenantId:N}:{issuer}:{assertionId}";
        if (!TryRecordReplayKey(replayKey, notOnOrAfter.Add(skew), now))
            return Task.FromResult(Fail("ASSERTION_REPLAY", "SAML assertion ID has already been consumed."));

        var nameId = assertion.Descendants().FirstOrDefault(e => e.Name.LocalName == "NameID")?.Value?.Trim();
        if (string.IsNullOrWhiteSpace(nameId))
            return Task.FromResult(Fail("MISSING_SUBJECT", "SAML assertion missing NameID."));

        string? email = null;
        var groups = new List<string>();
        foreach (var attr in assertion.Descendants().Where(e => e.Name.LocalName == "Attribute"))
        {
            var name = attr.Attribute("Name")?.Value ?? "";
            var values = attr.Elements().Where(e => e.Name.LocalName == "AttributeValue")
                .Select(e => e.Value.Trim()).Where(v => v.Length > 0).ToList();
            if (name.Contains("email", StringComparison.OrdinalIgnoreCase) && values.Count > 0)
                email ??= values[0];
            else if (name.Contains("group", StringComparison.OrdinalIgnoreCase) || name.Contains("role", StringComparison.OrdinalIgnoreCase))
                groups.AddRange(values);
        }

        return Task.FromResult(new FederationValidationResult(
            true, null, null, nameId, email, issuer, assertionId, groups.Distinct(StringComparer.OrdinalIgnoreCase).ToList()));
    }

    public FederationValidationResult ValidateLdapsPolicy(LdapsConnectionPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(policy.DirectoryUri) || !Uri.TryCreate(policy.DirectoryUri, UriKind.Absolute, out var uri))
            return Fail("INVALID_LDAP_URI", "Directory URI must be an absolute URI.");

        if (!string.Equals(uri.Scheme, "ldaps", StringComparison.OrdinalIgnoreCase))
            return Fail("PLAINTEXT_LDAP_FORBIDDEN", "Outbound directory connections must use ldaps://; plaintext ldap:// is forbidden.");

        if (!policy.ValidateServerCertificate || !policy.ValidateHostname)
            return Fail("INSECURE_TLS_POLICY", "LDAPS requires both server certificate and hostname validation.");

        return new FederationValidationResult(true, null, null, null, null, uri.Host, null, Array.Empty<string>());
    }

    /// <summary>
    /// Computes canonical unsigned assertion payload bytes for deterministic SAML RSA-SHA256 signing/verification.
    /// </summary>
    public static byte[] CanonicalizeAssertionWithoutSignature(XElement assertion)
    {
        var clone = new XElement(assertion);
        clone.Elements().Where(e => e.Name.LocalName == "Signature").Remove();
        return Encoding.UTF8.GetBytes(clone.ToString(SaveOptions.DisableFormatting));
    }

    private static bool VerifySamlAssertionSignature(XElement assertion, XElement signatureEl, string signatureValueBase64, string certOrPubKeyPem)
    {
        try
        {
            var sigBytes = Convert.FromBase64String(signatureValueBase64);
            var payloadBytes = CanonicalizeAssertionWithoutSignature(assertion);

            if (certOrPubKeyPem.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
            {
                using var cert = X509Certificate2.CreateFromPem(certOrPubKeyPem);
                using var rsa = cert.GetRSAPublicKey();
                if (rsa is not null)
                    return rsa.VerifyData(payloadBytes, sigBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var ecdsa = cert.GetECDsaPublicKey();
                if (ecdsa is not null)
                    return ecdsa.VerifyData(payloadBytes, sigBytes, HashAlgorithmName.SHA256);
                return false;
            }

            using var rsaPub = RSA.Create();
            rsaPub.ImportFromPem(certOrPubKeyPem);
            return rsaPub.VerifyData(payloadBytes, sigBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    private static SecurityKey ParseSigningKey(string pemOrSecret)
    {
        var trimmed = pemOrSecret.Trim();
        if (trimmed.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            var cert = X509Certificate2.CreateFromPem(trimmed);
            return new X509SecurityKey(cert);
        }

        if (trimmed.Contains("BEGIN PUBLIC KEY", StringComparison.Ordinal) ||
            trimmed.Contains("BEGIN RSA PUBLIC KEY", StringComparison.Ordinal))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(trimmed);
            return new RsaSecurityKey(rsa);
        }

        if (trimmed.Contains("BEGIN EC PUBLIC KEY", StringComparison.Ordinal))
        {
            var ec = ECDsa.Create();
            ec.ImportFromPem(trimmed);
            return new ECDsaSecurityKey(ec);
        }

        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(trimmed));
    }

    private bool TryRecordReplayKey(string key, DateTime expiresAtUtc, DateTime now)
    {
        // Opportunistically purge expired replay entries
        foreach (var kv in _seenReplayKeys)
        {
            if (kv.Value < now)
                _seenReplayKeys.TryRemove(kv.Key, out _);
        }

        return _seenReplayKeys.TryAdd(key, expiresAtUtc);
    }

    private static FederationValidationResult Fail(string code, string message) =>
        new(false, code, message, null, null, null, null, Array.Empty<string>());
}
