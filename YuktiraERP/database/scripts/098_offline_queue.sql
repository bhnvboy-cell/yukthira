-- Migration 098: Offline entry queue (E14)
-- Idempotency key per queued entry, ordered replay, conflict (no silent
-- overwrite). Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.offline_queue_entries (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "DeviceId" VARCHAR(100) NOT NULL DEFAULT '',
    "UserId" VARCHAR(200) NOT NULL DEFAULT '',
    "IdempotencyKey" VARCHAR(100) NOT NULL,
    "SequenceNumber" BIGINT NOT NULL DEFAULT 0,
    "EntityType" VARCHAR(80) NOT NULL DEFAULT '',
    "Operation" VARCHAR(20) NOT NULL DEFAULT '',
    "RecordId" UUID NOT NULL,
    "ClientVersion" INT NOT NULL DEFAULT 0,
    "PayloadJson" TEXT NOT NULL DEFAULT '{}',
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Queued',
    "ErrorMessage" VARCHAR(1000) NOT NULL DEFAULT '',
    "ReplayedAtUtc" TIMESTAMP,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_offline_queue_idempotency
    ON yuktira_core.offline_queue_entries("TenantId", "IdempotencyKey");
CREATE INDEX IF NOT EXISTS idx_offline_queue_replay
    ON yuktira_core.offline_queue_entries("TenantId", "DeviceId", "Status", "SequenceNumber");

COMMENT ON TABLE yuktira_core.offline_queue_entries IS
    'Offline entry queue (E14): idempotency key per entry, ordered replay, conflict on Version mismatch.';
