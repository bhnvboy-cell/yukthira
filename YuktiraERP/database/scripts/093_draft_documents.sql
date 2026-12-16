-- Migration 093: Drafts (E7)
-- Park/resume/hand-over/expire. Drafts never post to stock or ledger.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.draft_documents (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "DocumentType" VARCHAR(64) NOT NULL DEFAULT '',
    "Title" VARCHAR(300) NOT NULL DEFAULT '',
    "OwnerUserId" VARCHAR(200) NOT NULL,
    "PayloadJson" TEXT NOT NULL DEFAULT '{}',
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Draft',
    "ExpiresAtUtc" TIMESTAMP NOT NULL DEFAULT (CURRENT_TIMESTAMP + INTERVAL '30 days'),
    "Version" INT NOT NULL DEFAULT 1,
    "HandedOverTo" VARCHAR(200) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_drafts_owner
    ON yuktira_core.draft_documents("TenantId", "OwnerUserId", "DocumentType", "Status");
CREATE INDEX IF NOT EXISTS idx_drafts_expiry
    ON yuktira_core.draft_documents("ExpiresAtUtc");

COMMENT ON TABLE yuktira_core.draft_documents IS
    'Drafts (E7): editable parked documents. They never post to stock or ledger.';
