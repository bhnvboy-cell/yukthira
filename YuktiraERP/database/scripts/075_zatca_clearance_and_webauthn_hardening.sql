-- 075_zatca_clearance_and_webauthn_hardening.sql
-- ZATCA Phase 2 clearance/stamp persistence and WebAuthn counter/revocation enforcement.
-- Rollback (forward corrective only; never drop tenant data automatically):
--   ALTER TABLE tax."EInvoiceSubmissions" DROP COLUMN IF EXISTS "CryptoStamp";
--   ALTER TABLE tax."EInvoiceSubmissions" DROP COLUMN IF EXISTS "ClearanceStatus";
--   ALTER TABLE tax."EInvoiceSubmissions" DROP COLUMN IF EXISTS "AuthorityRef";
--   ALTER TABLE "WebAuthnCredentials" DROP COLUMN IF EXISTS "RevokedAt";

-- ── ZATCA e-invoice UBL + envelope stamp + clearance state ──────────────────
ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "UblXml" text NOT NULL DEFAULT '';

ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "UblHash" varchar(64) NOT NULL DEFAULT '';

ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "CryptoStamp" text NOT NULL DEFAULT '';

ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "ClearanceStatus" varchar(20) NOT NULL DEFAULT 'NOT_SUBMITTED';

ALTER TABLE tax."EInvoiceSubmissions"
    ADD COLUMN IF NOT EXISTS "AuthorityRef" varchar(120) NOT NULL DEFAULT '';

CREATE INDEX IF NOT EXISTS ix_einvoice_submissions_tenant_clearance
    ON tax."EInvoiceSubmissions" ("TenantId", "ClearanceStatus");

-- ── WebAuthn credentials (PascalCase table matching the EF model) ───────────
CREATE TABLE IF NOT EXISTS "WebAuthnCredentials" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "CredentialId" varchar(512) NOT NULL,
    "PublicKeyBase64" text NOT NULL DEFAULT '',
    "DeviceName" varchar(120) NOT NULL DEFAULT 'Passkey',
    "SignCount" bigint NOT NULL DEFAULT 0,
    "RevokedAt" timestamptz NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_webauthn_credentials_tenant_credential
    ON "WebAuthnCredentials" ("TenantId", "CredentialId");

-- Keep the legacy snake_case table usable when it is present in older databases.
ALTER TABLE IF EXISTS webauthn_credentials
    ADD COLUMN IF NOT EXISTS revoked_at timestamptz NULL;
