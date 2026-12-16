-- Migration 100: Migration cockpit loads (X8)
-- Staged master-data loads with mapping, reconciliation and rollback.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.migration_loads (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "ObjectType" VARCHAR(64) NOT NULL,
    "SourceFileName" VARCHAR(300) NOT NULL DEFAULT '',
    "MappingJson" TEXT NOT NULL DEFAULT '{}',
    "StagedJson" TEXT NOT NULL DEFAULT '[]',
    "StagedRows" INT NOT NULL DEFAULT 0,
    "ValidRows" INT NOT NULL DEFAULT 0,
    "ErrorRows" INT NOT NULL DEFAULT 0,
    "TotalSourceValue" NUMERIC(18,2) NOT NULL DEFAULT 0,
    "TotalExistingValue" NUMERIC(18,2) NOT NULL DEFAULT 0,
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Staged',
    "RollbackJson" TEXT NOT NULL DEFAULT '{}',
    "Actor" VARCHAR(200) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_migration_loads_status
    ON yuktira_core.migration_loads("TenantId", "ObjectType", "Status");

COMMENT ON TABLE yuktira_core.migration_loads IS
    'Migration cockpit (X8): staged loads, mapping, reconciliation and rollback snapshots.';
