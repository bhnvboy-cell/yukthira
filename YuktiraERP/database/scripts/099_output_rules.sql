-- Migration 099: Output determination rules (A5)
-- Which outputs (print, e-mail, EDI) a document produces, by priority.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.output_rules (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "Name" VARCHAR(200) NOT NULL,
    "DocumentType" VARCHAR(64) NOT NULL,
    "ConditionJson" TEXT NOT NULL DEFAULT '{}',
    "OutputType" VARCHAR(20) NOT NULL DEFAULT 'PRINT',
    "Recipient" VARCHAR(300) NOT NULL DEFAULT '',
    "Medium" VARCHAR(20) NOT NULL DEFAULT 'PRINT',
    "Priority" INT NOT NULL DEFAULT 100,
    "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_output_rules_lookup
    ON yuktira_core.output_rules("TenantId", "DocumentType", "IsActive", "Priority");

COMMENT ON TABLE yuktira_core.output_rules IS
    'Output determination (A5): conditions decide PRINT/EMAIL/EDI outputs per document type.';
