-- 057_phase3_identity_security_gdpr.sql
-- Phase 3: Enterprise SSO (OIDC/SAML/LDAP), MFA Recovery & WebAuthn Passkeys,
-- SAP-style Org-Level Authorization & Field Masking, Scoped OAuth2 Clients, GDPR Tooling.
-- Rollback notes:
--   DROP TABLE IF EXISTS gdpr_consent_and_requests;
--   DROP TABLE IF EXISTS oauth_client_scopes;
--   DROP TABLE IF EXISTS org_authorization_rules;
--   DROP TABLE IF EXISTS webauthn_credentials;
--   DROP TABLE IF EXISTS mfa_recovery_codes;
--   DROP TABLE IF EXISTS tenant_identity_providers;

CREATE TABLE IF NOT EXISTS tenant_identity_providers (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    provider_type VARCHAR(20) NOT NULL DEFAULT 'OIDC',
    name VARCHAR(100) NOT NULL,
    issuer_or_entity_id VARCHAR(500) NOT NULL DEFAULT '',
    client_id_or_sso_url VARCHAR(500) NOT NULL DEFAULT '',
    encrypted_client_secret_or_cert TEXT NOT NULL DEFAULT '',
    group_role_mapping_json TEXT NOT NULL DEFAULT '{}',
    jit_provisioning_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    enforce_mfa BOOLEAN NOT NULL DEFAULT FALSE,
    enforced_roles_csv VARCHAR(500) NOT NULL DEFAULT 'SUPER_ADMIN,ADMIN',
    is_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    allowed_cors_origins_csv VARCHAR(1000) NOT NULL DEFAULT '',
    allowed_ip_cidrs_csv VARCHAR(1000) NOT NULL DEFAULT '',
    rate_limit_per_minute INT NOT NULL DEFAULT 300,
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS ix_tenant_idp_tenant_enabled
    ON tenant_identity_providers (tenant_id, is_enabled);

CREATE TABLE IF NOT EXISTS mfa_recovery_codes (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    user_id UUID NOT NULL,
    code_hash VARCHAR(128) NOT NULL,
    is_used BOOLEAN NOT NULL DEFAULT FALSE,
    used_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS ix_mfa_recovery_user
    ON mfa_recovery_codes (tenant_id, user_id, is_used);

CREATE TABLE IF NOT EXISTS webauthn_credentials (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    user_id UUID NOT NULL,
    credential_id VARCHAR(512) NOT NULL,
    public_key_base64 TEXT NOT NULL,
    device_name VARCHAR(120) NOT NULL DEFAULT 'Passkey',
    sign_count BIGINT NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_webauthn_cred_id
    ON webauthn_credentials (tenant_id, credential_id);

CREATE TABLE IF NOT EXISTS org_authorization_rules (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    role_name VARCHAR(80) NOT NULL,
    username VARCHAR(120) NULL,
    company_code VARCHAR(40) NOT NULL DEFAULT '*',
    plant VARCHAR(40) NOT NULL DEFAULT '*',
    warehouse VARCHAR(40) NOT NULL DEFAULT '*',
    cost_center VARCHAR(40) NOT NULL DEFAULT '*',
    sales_org VARCHAR(40) NOT NULL DEFAULT '*',
    masked_fields_csv VARCHAR(500) NOT NULL DEFAULT '',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS ix_org_auth_tenant_role
    ON org_authorization_rules (tenant_id, role_name, is_active);

CREATE TABLE IF NOT EXISTS oauth_client_scopes (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    client_id VARCHAR(120) NOT NULL,
    client_name VARCHAR(200) NOT NULL,
    secret_hash VARCHAR(128) NOT NULL,
    scopes_csv VARCHAR(1000) NOT NULL DEFAULT 'api:read',
    allowed_ip_cidrs_csv VARCHAR(1000) NOT NULL DEFAULT '',
    rate_limit_per_minute INT NOT NULL DEFAULT 120,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_oauth_client_tenant_client
    ON oauth_client_scopes (tenant_id, client_id);

CREATE TABLE IF NOT EXISTS gdpr_consent_and_requests (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    record_type VARCHAR(40) NOT NULL,
    subject_id VARCHAR(200) NOT NULL,
    purpose_or_reason VARCHAR(500) NOT NULL DEFAULT '',
    is_granted_or_hold_active BOOLEAN NOT NULL DEFAULT TRUE,
    status VARCHAR(40) NOT NULL DEFAULT 'Active',
    retain_until_utc TIMESTAMPTZ NULL,
    processed_by VARCHAR(120) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE INDEX IF NOT EXISTS ix_gdpr_tenant_subject_type
    ON gdpr_consent_and_requests (tenant_id, subject_id, record_type);
