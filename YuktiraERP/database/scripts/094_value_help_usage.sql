-- Migration 094: Value help usage (E2)
-- Recent and favorite entries per user and value-help kind.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.value_help_usage (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "UserId" VARCHAR(200) NOT NULL,
    "Kind" VARCHAR(50) NOT NULL,
    "Value" VARCHAR(200) NOT NULL,
    "Label" VARCHAR(300) NOT NULL DEFAULT '',
    "IsFavorite" BOOLEAN NOT NULL DEFAULT FALSE,
    "LastUsedAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_value_help_usage
    ON yuktira_core.value_help_usage("TenantId", "UserId", "Kind", "Value");
CREATE INDEX IF NOT EXISTS idx_value_help_usage_recent
    ON yuktira_core.value_help_usage("TenantId", "UserId", "Kind", "LastUsedAtUtc");

COMMENT ON TABLE yuktira_core.value_help_usage IS
    'Value help recent/favorites per user (E2). One shared implementation for every screen.';
