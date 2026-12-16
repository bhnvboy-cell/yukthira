-- Migration 089: Integration queue as a subscriber of the canonical outbox (D-004)
-- Columns match the EF model (quoted PascalCase). Defensive: skips cleanly when
-- the queue table does not exist on this database.
-- Schema: yuktira_integration

DO $$
BEGIN
    IF to_regclass('yuktira_integration.integration_queue') IS NULL THEN
        RAISE NOTICE '089_integration_queue_outbox_link skipped: integration_queue does not exist';
        RETURN;
    END IF;

    EXECUTE 'ALTER TABLE yuktira_integration.integration_queue ADD COLUMN IF NOT EXISTS "SourceOutboxMessageId" UUID';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS uq_integration_queue_source_outbox ON yuktira_integration.integration_queue("SourceOutboxMessageId") WHERE "SourceOutboxMessageId" IS NOT NULL';
    EXECUTE 'COMMENT ON COLUMN yuktira_integration.integration_queue."SourceOutboxMessageId" IS ''Canonical outbox message that produced this queue row (D-004 idempotent replay).''';
END $$;
