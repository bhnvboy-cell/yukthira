-- Migration 097: Mass change runs (E13)
-- Tracked runs with affected ids, changes, approval status and rollback info.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.mass_change_runs (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "EntityType" VARCHAR(64) NOT NULL,
    "IdsJson" TEXT NOT NULL DEFAULT '[]',
    "ChangesJson" TEXT NOT NULL DEFAULT '{}',
    "AffectedCount" INT NOT NULL DEFAULT 0,
    "Status" VARCHAR(30) NOT NULL DEFAULT 'Previewed',
    "Actor" VARCHAR(200) NOT NULL DEFAULT '',
    "RollbackJson" TEXT NOT NULL DEFAULT '{}',
    "AppliedAtUtc" TIMESTAMP,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_mass_change_runs_status
    ON yuktira_core.mass_change_runs("TenantId", "Status");

COMMENT ON TABLE yuktira_core.mass_change_runs IS
    'Mass change runs (E13): preview, approval threshold, applied changes and rollback information.';
