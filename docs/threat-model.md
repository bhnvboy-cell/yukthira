# YuktiraERP Threat Model (STRIDE)

## 1. System Boundaries & Trust Zones

- **Internet / Browser / Mobile / B2B Partners** -> TLS Reverse Proxy (nginx/Traefik/Ingress)
- **Web UI (`YuktiraERP.Web`, port 5001)** -> Razor Pages + cookie auth + reverse proxy to API
- **Core API (`YuktiraERP.Api`, port 5000)** -> JWT Bearer + Scoped OAuth2 + Tenant Middleware + EF Core
- **PostgreSQL 18** -> Schema-per-module, row-level `TenantId` query filters, AES-256-GCM encrypted PII columns
- **Background Workers & Outbox** -> SignalR, MRP scheduler, integration queue, EDI/webhook dispatchers

## 2. STRIDE Analysis & Mitigations

| Threat Category | Example Threat | Mitigation in YuktiraERP |
| --- | --- | --- |
| **Spoofing** | Forged JWT, replay of webhook or step-up token | Strong HMAC-SHA256 JWT secret, OIDC/SAML/LDAP SSO, TOTP + recovery codes + WebAuthn passkeys, 300s replay window on `X-Yuktira-Signature` and step-up tokens |
| **Tampering** | Cross-tenant IDOR, concurrent overwrite, ledger tampering | EF Core global `TenantId` query filters, `[ConcurrencyCheck] Version`, AES-256-GCM authenticated encryption, immutable posted GL documents (reversal-only) |
| **Repudiation** | Unattributed approval, price change, or data erasure | `AuditInterceptor` logging user/tenant/timestamp/diff, GDPR export/erasure/legal-hold audit trail |
| **Information Disclosure** | Leakage of salary/bank PII, cross-tenant query leak | `OrgAuthorizationService` field masking (`***MASKED***`), AES-256-GCM column encryption with key rotation, no secrets in `appsettings.json` |
| **Denial of Service** | Unbounded list queries, brute-force login, API flooding | `[UsePaging(MaxPageSize=200)]`, bounded `page`/`pageSize`, `ApiThrottlingMiddleware`, account lockout on failed logins |
| **Elevation of Privilege** | Role escalation, unauthorized plant/company access | `[Authorize(Policy=...)]`, SoD engine, SAP-style `OrgAuthorizationRuleEntity` checks, step-up auth for sensitive operations |

## 3. Residual Risks & Operational Controls

- **Key Management**: Default ephemeral fallback key is strictly for Development; production deployments must configure `IKeyProvider` (env/file/KMS/Vault).
- **IdP Signature Verification**: Production OIDC/SAML integrations should validate IdP JWKS / X.509 XML signatures at the gateway or IdP SDK layer before invoking callback provisioning.
