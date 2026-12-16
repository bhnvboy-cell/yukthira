using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class TenantIdentityProviderEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(20)] public string ProviderType { get; set; } = "OIDC"; // OIDC, SAML, LDAP
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string IssuerOrEntityId { get; set; } = "";
    [MaxLength(500)] public string ClientIdOrSsoUrl { get; set; } = "";
    public string EncryptedClientSecretOrCert { get; set; } = "";
    public string GroupRoleMappingJson { get; set; } = "{}";
    public bool JitProvisioningEnabled { get; set; } = true;
    public bool EnforceMfa { get; set; }
    [MaxLength(500)] public string EnforcedRolesCsv { get; set; } = "SUPER_ADMIN,ADMIN";
    public bool IsEnabled { get; set; } = true;
    [MaxLength(1000)] public string AllowedCorsOriginsCsv { get; set; } = "";
    [MaxLength(1000)] public string AllowedIpCidrsCsv { get; set; } = "";
    public int RateLimitPerMinute { get; set; } = 300;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class MfaRecoveryCodeEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    [MaxLength(128)] public string CodeHash { get; set; } = "";
    public bool IsUsed { get; set; }
    public DateTime? UsedAt { get; set; }
}

public class WebAuthnCredentialEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    [MaxLength(512)] public string CredentialId { get; set; } = "";
    public string PublicKeyBase64 { get; set; } = "";
    [MaxLength(120)] public string DeviceName { get; set; } = "Passkey";
    public long SignCount { get; set; }
    [MaxLength(120)] public string? PendingChallenge { get; set; }
    public DateTime? PendingChallengeExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public class OrgAuthorizationRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string RoleName { get; set; } = "";
    [MaxLength(120)] public string? Username { get; set; }
    [MaxLength(40)] public string CompanyCode { get; set; } = "*";
    [MaxLength(40)] public string Plant { get; set; } = "*";
    [MaxLength(40)] public string Warehouse { get; set; } = "*";
    [MaxLength(40)] public string CostCenter { get; set; } = "*";
    [MaxLength(40)] public string SalesOrg { get; set; } = "*";
    [MaxLength(500)] public string MaskedFieldsCsv { get; set; } = "";
    public bool IsActive { get; set; } = true;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class OAuthClientScopeEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string ClientId { get; set; } = "";
    [MaxLength(200)] public string ClientName { get; set; } = "";
    [MaxLength(128)] public string SecretHash { get; set; } = "";
    [MaxLength(1000)] public string ScopesCsv { get; set; } = "api:read";
    [MaxLength(1000)] public string AllowedIpCidrsCsv { get; set; } = "";
    public int RateLimitPerMinute { get; set; } = 120;
    public bool IsActive { get; set; } = true;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class GdprConsentAndRequestEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string RecordType { get; set; } = "CONSENT"; // CONSENT, EXPORT_REQUEST, ERASURE_REQUEST, LEGAL_HOLD
    [MaxLength(200)] public string SubjectId { get; set; } = "";
    [MaxLength(500)] public string PurposeOrReason { get; set; } = "";
    public bool IsGrantedOrHoldActive { get; set; } = true;
    [MaxLength(40)] public string Status { get; set; } = "Active";
    public DateTime? RetainUntilUtc { get; set; }
    [MaxLength(120)] public string? ProcessedBy { get; set; }
}
