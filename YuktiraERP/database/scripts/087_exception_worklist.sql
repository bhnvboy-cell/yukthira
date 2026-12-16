-- Migration 087: Exception worklist (A9)
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.exception_worklist_items (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "ExceptionKey" VARCHAR(200) NOT NULL,
    "ExceptionType" VARCHAR(80) NOT NULL,
    "Severity" VARCHAR(20) NOT NULL DEFAULT 'Medium',
    "SourceModule" VARCHAR(20) NOT NULL DEFAULT '',
    "DocumentType" VARCHAR(64) NOT NULL DEFAULT '',
    "DocumentId" VARCHAR(100) NOT NULL DEFAULT '',
    "Description" VARCHAR(1000) NOT NULL DEFAULT '',
    "Owner" VARCHAR(200) NOT NULL DEFAULT '',
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Open',
    "RetryCount" INT NOT NULL DEFAULT 0,
    "LastRetriedAtUtc" TIMESTAMP,
    "Resolution" VARCHAR(1000) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_exception_worklist_key
    ON yuktira_core.exception_worklist_items("TenantId", "ExceptionKey", "Status");
CREATE INDEX IF NOT EXISTS idx_exception_worklist_status
    ON yuktira_core.exception_worklist_items("TenantId", "Status", "Severity");

COMMENT ON TABLE yuktira_core.exception_worklist_items IS
    'Exception worklist (A9): each item has owner, age, status and a retry action.';
