-- Migration 091: Electronic signatures (X5)
-- 21 CFR Part 11 / Annex 11 style: signer, meaning, reason, tamper-evident hash.
-- Insert-only: rows can never be updated or deleted. Columns match the EF
-- model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.electronic_signatures (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "DocumentType" VARCHAR(64) NOT NULL,
    "DocumentId" VARCHAR(100) NOT NULL,
    "Signer" VARCHAR(200) NOT NULL,
    "Meaning" VARCHAR(200) NOT NULL,
    "ReasonCode" VARCHAR(40) NOT NULL DEFAULT '',
    "SignedAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "PayloadHash" CHAR(64) NOT NULL,
    "PayloadSummary" VARCHAR(500) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_e_signatures_document
    ON yuktira_core.electronic_signatures("TenantId", "DocumentType", "DocumentId");
CREATE INDEX IF NOT EXISTS idx_e_signatures_hash
    ON yuktira_core.electronic_signatures("PayloadHash");

CREATE OR REPLACE RULE e_signatures_no_update AS
    ON UPDATE TO yuktira_core.electronic_signatures DO INSTEAD NOTHING;
CREATE OR REPLACE RULE e_signatures_no_delete AS
    ON DELETE TO yuktira_core.electronic_signatures DO INSTEAD NOTHING;

COMMENT ON TABLE yuktira_core.electronic_signatures IS
    'Insert-only electronic signatures (X5): re-authenticated signer, meaning, reason, SHA-256 payload hash.';
