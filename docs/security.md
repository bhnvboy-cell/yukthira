# YuktiraERP Security Architecture & Controls Mapping

> **Disclaimer**: YuktiraERP is **not** formally certified for ISO/IEC 27001 or SOC 2 Type II. The table below maps implemented technical controls to common framework criteria to assist your internal audit and compliance teams.

## 1. Identity, SSO & MFA

- **Federated SSO**: Per-tenant OIDC, SAML 2.0, and LDAP bind configurations (`TenantIdentityProviderEntity`) with JIT user provisioning and IdP group-to-role mapping (`/api/v1/sso/providers`, `/api/v1/sso/oidc/callback`, `/api/v1/sso/saml/acs`).
- **SCIM 2.0 Provisioning**: `/scim/v2/Users` and `/scim/v2/Groups` for automated lifecycle sync from Okta / Azure AD / Keycloak.
- **MFA Hardening**: TOTP authenticator, single-use SHA-256 hashed recovery codes (`/api/v1/auth/mfa/recovery-codes`), WebAuthn passkey registration (`/api/v1/auth/webauthn/*`), role/tenant MFA enforcement, and 5-minute HMAC-signed step-up tokens (`/api/v1/auth/step-up`).

## 2. Authorization, Field Masking & OAuth2

- **SAP-Style Org Authorization**: `OrgAuthorizationRuleEntity` + `IOrgAuthorizationService` restrict access by `CompanyCode`, `Plant`, `Warehouse`, `CostCenter`, and `SalesOrg`.
- **Field-Level Masking**: Policy-driven masking (`***MASKED***`) for sensitive attributes (`Salary`, `BankAccount`, `TaxId`).
- **Scoped OAuth2 Clients**: `POST /oauth/token` (`client_credentials` grant) with SHA-256 hashed client secrets, least-privilege scopes, and per-client rate limits.

## 3. Cryptography & Key Rotation

- **AES-256-GCM**: Authenticated column encryption (`gcm:<keyId>:<nonce>:<tag>:<cipher>`) via `AesEncryptionService`, with backward-compatible legacy CBC decryption and `RotateReEncrypt`.
- **Pluggable `IKeyProvider`**: Supports versioned keys via environment variables (`Encryption:Keys`), key files (`Encryption:KeyFilePath`), and external KMS/Vault configuration.

### Key Rotation Procedure
1. Add the new 256-bit key under `Encryption:Keys:v2` and set `Encryption:CurrentKeyId=v2` (keep `v1` present for decryption).
2. Run a background re-encryption pass calling `AesEncryptionService.RotateReEncrypt(...)` on encrypted columns.
3. Once all rows carry the `gcm:v2:` prefix, retire `v1`.

## 4. GDPR & Privacy Tooling

- **Consent & Legal Hold**: `POST /api/v1/gdpr/consents`, `POST /api/v1/gdpr/legal-holds`.
- **DSAR Export & Erasure**: `GET /api/v1/gdpr/export/{subjectId}` and `POST /api/v1/gdpr/erase/{subjectId}` (blocks erasure with `409 Conflict` when an active legal hold exists).
- **RoPA Export**: `GET /api/v1/gdpr/ropa`.

## 5. ISO 27001 / SOC 2 Technical Controls Mapping

| Framework Control | YuktiraERP Technical Control | Evidence |
| --- | --- | --- |
| ISO A.5.15 / SOC2 CC6.1 (Access Control) | RBAC, SoD engine, `[Authorize(Policy=...)]`, Org-level auth | `SsoScimController`, `OrgAuthorizationService` |
| ISO A.8.5 / SOC2 CC6.1 (Authentication) | OIDC/SAML SSO, TOTP + recovery codes + WebAuthn, forced password change | `AuthService`, `MfaHardeningService` |
| ISO A.8.24 / SOC2 CC6.7 (Cryptography) | AES-256-GCM + versioned `IKeyProvider` + HMAC-SHA256 webhooks | `AesEncryptionService`, `KeyProvider`, `WebhookService` |
| ISO A.8.15 / SOC2 CC7.2 (Logging & Monitoring) | `AuditInterceptor`, `CorrelationIdMiddleware`, OpenTelemetry/Prometheus | `YuktiraDbContext`, `CorrelationIdMiddleware` |
| ISO A.5.34 / GDPR Art. 15/17/30 | DSAR export, legal-hold-aware anonymization, RoPA export | `SecurityComplianceController` |
| ISO A.8.8 / SOC2 CC7.1 (Vulnerability Mgmt) | CI dependency scan, Gitleaks, Trivy, CodeQL, OWASP ZAP baseline | `.github/workflows/ci.yml` |
