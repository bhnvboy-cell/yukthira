-- Migration 086: Status management (A10)
-- Configurable transitions + insert-only status log. Columns match the EF
-- model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.status_transition_rules (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "ObjectType" VARCHAR(64) NOT NULL,
    "FromStatus" VARCHAR(40) NOT NULL,
    "ToStatus" VARCHAR(40) NOT NULL,
    "ActionCode" VARCHAR(40) NOT NULL DEFAULT '',
    "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_status_rules_transition
    ON yuktira_core.status_transition_rules("TenantId", "ObjectType", "FromStatus", "ToStatus");

CREATE TABLE IF NOT EXISTS yuktira_core.document_status_logs (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "ObjectType" VARCHAR(64) NOT NULL,
    "ObjectId" VARCHAR(100) NOT NULL,
    "FromStatus" VARCHAR(40) NOT NULL,
    "ToStatus" VARCHAR(40) NOT NULL,
    "ActionCode" VARCHAR(40) NOT NULL DEFAULT '',
    "Actor" VARCHAR(200) NOT NULL DEFAULT '',
    "OccurredAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "Reason" VARCHAR(500) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_status_logs_object
    ON yuktira_core.document_status_logs("TenantId", "ObjectType", "ObjectId");
CREATE INDEX IF NOT EXISTS idx_status_logs_time
    ON yuktira_core.document_status_logs("OccurredAtUtc");

CREATE OR REPLACE RULE status_logs_no_update AS
    ON UPDATE TO yuktira_core.document_status_logs DO INSTEAD NOTHING;
CREATE OR REPLACE RULE status_logs_no_delete AS
    ON DELETE TO yuktira_core.document_status_logs DO INSTEAD NOTHING;

COMMENT ON TABLE yuktira_core.document_status_logs IS
    'Insert-only status transition log (A10). Corrections are new transitions, never edits.';
