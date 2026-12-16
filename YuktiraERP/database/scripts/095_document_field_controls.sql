-- Migration 095: Document field control (E5)
-- Per tenant, role and document type: Required / Optional / ReadOnly / Hidden.
-- Enforced server-side, not only in the UI. Columns match the EF model.
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.document_field_controls (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "Role" VARCHAR(80) NOT NULL DEFAULT '*',
    "DocumentType" VARCHAR(64) NOT NULL,
    "FieldName" VARCHAR(120) NOT NULL,
    "State" VARCHAR(20) NOT NULL DEFAULT 'Optional',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_document_field_controls
    ON yuktira_core.document_field_controls("TenantId", "Role", "DocumentType", "FieldName");

COMMENT ON TABLE yuktira_core.document_field_controls IS
    'Field control per tenant/role/document type (E5). States: Required, Optional, ReadOnly, Hidden.';
