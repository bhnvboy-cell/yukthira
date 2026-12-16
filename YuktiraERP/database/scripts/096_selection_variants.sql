-- Migration 096: Selection screen variants (T7)
-- Saved selections per user and role (shared variants). Columns match the EF
-- model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.selection_variants (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "UserId" VARCHAR(200) NOT NULL,
    "Role" VARCHAR(80) NOT NULL DEFAULT '',
    "TCode" VARCHAR(40) NOT NULL,
    "Name" VARCHAR(100) NOT NULL,
    "FilterJson" TEXT NOT NULL DEFAULT '{}',
    "IsShared" BOOLEAN NOT NULL DEFAULT FALSE,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_selection_variants_owner
    ON yuktira_core.selection_variants("TenantId", "UserId", "TCode", "Name");
CREATE INDEX IF NOT EXISTS idx_selection_variants_shared
    ON yuktira_core.selection_variants("TenantId", "Role", "IsShared");

COMMENT ON TABLE yuktira_core.selection_variants IS
    'Saved selection variants (T7) per user and shared per role.';
