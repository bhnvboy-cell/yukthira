using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Tests;

public class FederationProviderTests
{
    private static (string privatePem, string publicPem, RSA rsa) CreateRsaPair()
    {
        var rsa = RSA.Create(2048);
        return (rsa.ExportRSAPrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem(), rsa);
    }

    private static string CreateSignedOidcJwt(
        RSA rsa,
        string issuer,
        string audience,
        string sub,
        string jti,
        DateTime notBefore,
        DateTime expires,
        string? nonce = null,
        string? email = null,
        string[]? groups = null)
    {
        var claims = new List<Claim>
        {
            new("sub", sub),
            new("jti", jti)
        };
        if (nonce != null) claims.Add(new("nonce", nonce));
        if (email != null) claims.Add(new("email", email));
        if (groups != null)
            foreach (var g in groups) claims.Add(new("groups", g));

        var creds = new SigningCredentials(new RsaSecurityKey(rsa), SecurityAlgorithms.RsaSha256);
        var token = new JwtSecurityToken(issuer, audience, claims, notBefore, expires, creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string CreateSignedSamlXml(
        RSA rsa,
        string assertionId,
        string issuer,
        string audience,
        string recipient,
        string nameId,
        DateTime notBefore,
        DateTime notOnOrAfter,
        bool includeSignature = true,
        bool tamperAfterSigning = false)
    {
        XNamespace saml = "urn:oasis:names:tc:SAML:2.0:assertion";
        XNamespace ds = "http://www.w3.org/2000/09/xmldsig#";

        var assertion = new XElement(saml + "Assertion",
            new XAttribute("ID", assertionId),
            new XAttribute("Version", "2.0"),
            new XElement(saml + "Issuer", issuer),
            new XElement(saml + "Subject",
                new XElement(saml + "NameID", nameId),
                new XElement(saml + "SubjectConfirmation",
                    new XElement(saml + "SubjectConfirmationData",
                        new XAttribute("Recipient", recipient)))),
            new XElement(saml + "Conditions",
                new XAttribute("NotBefore", notBefore.ToString("O")),
                new XAttribute("NotOnOrAfter", notOnOrAfter.ToString("O")),
                new XElement(saml + "AudienceRestriction",
                    new XElement(saml + "Audience", audience))),
            new XElement(saml + "AttributeStatement",
                new XElement(saml + "Attribute",
                    new XAttribute("Name", "email"),
                    new XElement(saml + "AttributeValue", "user@corp.example")),
                new XElement(saml + "Attribute",
                    new XAttribute("Name", "groups"),
                    new XElement(saml + "AttributeValue", "ERP_FINANCE"))));

        if (includeSignature)
        {
            var canonical = FederationValidationService.CanonicalizeAssertionWithoutSignature(assertion);
            var sig = rsa.SignData(canonical, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            assertion.Add(new XElement(ds + "Signature",
                new XElement(ds + "SignatureValue", Convert.ToBase64String(sig))));
        }

        if (tamperAfterSigning)
        {
            assertion.Descendants(saml + "NameID").First().Value = "attacker@corp.example";
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(assertion.ToString(SaveOptions.DisableFormatting)));
    }

    [Fact]
    public async Task Oidc_AcceptsValidToken_AndBlocksReplayIssuerAudienceSignatureAndExpiry()
    {
        var now = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);
        var sut = new FederationValidationService(() => now);
        var tenant = Guid.NewGuid();
        var (_, pubPem, rsa) = CreateRsaPair();
        var (_, otherPubPem, otherRsa) = CreateRsaPair();

        var validToken = CreateSignedOidcJwt(
            rsa, "https://idp.example.com", "yuktira-erp", "ext-sub-1", "jti-001",
            now.AddMinutes(-1), now.AddMinutes(10), nonce: "nonce-xyz", email: "ali@example.com", groups: ["FIN_ADMIN"]);

        var ok = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, validToken, "https://idp.example.com", "yuktira-erp", pubPem, ExpectedNonce: "nonce-xyz"));
        Assert.True(ok.IsValid);
        Assert.Equal("ext-sub-1", ok.ExternalSubject);
        Assert.Equal("ali@example.com", ok.Email);
        Assert.Contains("FIN_ADMIN", ok.Groups);

        // Replay must fail closed
        var replay = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, validToken, "https://idp.example.com", "yuktira-erp", pubPem, ExpectedNonce: "nonce-xyz"));
        Assert.False(replay.IsValid);
        Assert.Equal("TOKEN_REPLAY", replay.ErrorCode);

        // Wrong signing key must fail closed
        var badSig = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, validToken, "https://idp.example.com", "yuktira-erp", otherPubPem));
        Assert.False(badSig.IsValid);
        Assert.Equal("INVALID_SIGNATURE", badSig.ErrorCode);

        // Wrong issuer
        var badIss = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, validToken, "https://evil.example.com", "yuktira-erp", pubPem));
        Assert.False(badIss.IsValid);
        Assert.Equal("ISSUER_MISMATCH", badIss.ErrorCode);

        // Wrong audience
        var badAud = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, validToken, "https://idp.example.com", "other-app", pubPem));
        Assert.False(badAud.IsValid);
        Assert.Equal("AUDIENCE_MISMATCH", badAud.ErrorCode);

        // Expired token
        var expiredToken = CreateSignedOidcJwt(
            rsa, "https://idp.example.com", "yuktira-erp", "ext-sub-1", "jti-002",
            now.AddHours(-2), now.AddMinutes(-30));
        var expired = await sut.ValidateOidcTokenAsync(new OidcValidationRequest(
            tenant, expiredToken, "https://idp.example.com", "yuktira-erp", pubPem));
        Assert.False(expired.IsValid);
        Assert.Equal("TOKEN_EXPIRED", expired.ErrorCode);

        rsa.Dispose();
        otherRsa.Dispose();
    }

    [Fact]
    public async Task Saml_AcceptsSignedAssertion_AndBlocksUnsignedTamperedReplayAndMismatches()
    {
        var now = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);
        var sut = new FederationValidationService(() => now);
        var tenant = Guid.NewGuid();
        var (_, pubPem, rsa) = CreateRsaPair();

        var validXml = CreateSignedSamlXml(
            rsa, "_id-1001", "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", "user-42",
            now.AddMinutes(-1), now.AddMinutes(5));

        var ok = await sut.ValidateSamlAssertionAsync(new SamlValidationRequest(
            tenant, validXml, "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", pubPem));
        Assert.True(ok.IsValid);
        Assert.Equal("user-42", ok.ExternalSubject);
        Assert.Contains("ERP_FINANCE", ok.Groups);

        // Replay must fail closed
        var replay = await sut.ValidateSamlAssertionAsync(new SamlValidationRequest(
            tenant, validXml, "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", pubPem));
        Assert.False(replay.IsValid);
        Assert.Equal("ASSERTION_REPLAY", replay.ErrorCode);

        // Unsigned must fail closed
        var unsignedXml = CreateSignedSamlXml(
            rsa, "_id-1002", "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", "user-42",
            now.AddMinutes(-1), now.AddMinutes(5), includeSignature: false);
        var unsigned = await sut.ValidateSamlAssertionAsync(new SamlValidationRequest(
            tenant, unsignedXml, "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", pubPem));
        Assert.False(unsigned.IsValid);
        Assert.Equal("UNSIGNED_ASSERTION", unsigned.ErrorCode);

        // Tampered after signing must fail closed
        var tamperedXml = CreateSignedSamlXml(
            rsa, "_id-1003", "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", "user-42",
            now.AddMinutes(-1), now.AddMinutes(5), tamperAfterSigning: true);
        var tampered = await sut.ValidateSamlAssertionAsync(new SamlValidationRequest(
            tenant, tamperedXml, "https://sts.corp.example", "urn:yuktira:erp",
            "https://erp.corp.example/api/v1/sso/saml/acs", pubPem));
        Assert.False(tampered.IsValid);
        Assert.Equal("INVALID_SIGNATURE", tampered.ErrorCode);

        // Wrong recipient
        var wrongRecipient = await sut.ValidateSamlAssertionAsync(new SamlValidationRequest(
            tenant, validXml, "https://sts.corp.example", "urn:yuktira:erp",
            "https://other.corp.example/acs", pubPem));
        Assert.False(wrongRecipient.IsValid);
        Assert.Equal("RECIPIENT_MISMATCH", wrongRecipient.ErrorCode);

        rsa.Dispose();
    }

    [Fact]
    public void Ldaps_RejectsPlaintextLdapAndDisabledTlsVerification()
    {
        var sut = new FederationValidationService();

        var ok = sut.ValidateLdapsPolicy(new LdapsConnectionPolicy("ldaps://ad.corp.example:636"));
        Assert.True(ok.IsValid);

        var plaintext = sut.ValidateLdapsPolicy(new LdapsConnectionPolicy("ldap://ad.corp.example:389"));
        Assert.False(plaintext.IsValid);
        Assert.Equal("PLAINTEXT_LDAP_FORBIDDEN", plaintext.ErrorCode);

        var noTls = sut.ValidateLdapsPolicy(new LdapsConnectionPolicy("ldaps://ad.corp.example:636", ValidateServerCertificate: false));
        Assert.False(noTls.IsValid);
        Assert.Equal("INSECURE_TLS_POLICY", noTls.ErrorCode);
    }
}
