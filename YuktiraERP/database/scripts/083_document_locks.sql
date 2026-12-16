-- Migration 083: Document locking (X4)
-- Pessimistic lock per document in change mode, with owner, timeout and
-- audited admin override. Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.document_locks (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "DocumentType" VARCHAR(50) NOT NULL,
    "DocumentId" VARCHAR(100) NOT NULL,
    "LockedBy" VARCHAR(200) NOT NULL DEFAULT '',
    "LockedByUserId" UUID,
    "LockedAt" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "ExpiresAt" TIMESTAMP NOT NULL,
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Locked',
    "ReleasedReason" VARCHAR(500),
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);

CREATE INDEX IF NOT EXISTS idx_document_locks_doc
    ON yuktira_core.document_locks("TenantId", "DocumentType", "DocumentId");
CREATE INDEX IF NOT EXISTS idx_document_locks_expires
    ON yuktira_core.document_locks("ExpiresAt");
CREATE UNIQUE INDEX IF NOT EXISTS uq_document_locks_active
    ON yuktira_core.document_locks("TenantId", "DocumentType", "DocumentId")
    WHERE "Status" = 'Locked';

COMMENT ON TABLE yuktira_core.document_locks IS
    'Pessimistic document locks for change mode (X4). Released on exit, timeout, or audited admin override.';
