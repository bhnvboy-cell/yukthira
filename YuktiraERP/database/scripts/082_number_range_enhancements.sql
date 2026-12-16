-- Migration 082: Number range enhancements (parallel-safe, gapless, exhaustion)
-- EF column names are quoted PascalCase.
-- Schema: yuktira_numberrange

ALTER TABLE yuktira_numberrange.number_range_definitions
    ADD COLUMN IF NOT EXISTS "FiscalYear" INT,
    ADD COLUMN IF NOT EXISTS "IsGapless" BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS "WarningThresholdPercent" INT,
    ADD COLUMN IF NOT EXISTS "BlockAtExhaustion" BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS "MaxNumber" BIGINT;

CREATE INDEX IF NOT EXISTS idx_number_range_definitions_tenant_module_prefix_year
    ON yuktira_numberrange.number_range_definitions("TenantId", "Module", "Prefix", "FiscalYear");

COMMENT ON COLUMN yuktira_numberrange.number_range_definitions."FiscalYear" IS 'Fiscal year for rollover; NULL means no rollover';
COMMENT ON COLUMN yuktira_numberrange.number_range_definitions."IsGapless" IS 'Gapless numbering: no gaps on transaction rollback';
COMMENT ON COLUMN yuktira_numberrange.number_range_definitions."WarningThresholdPercent" IS 'Warn at this percent of max (e.g. 80)';
COMMENT ON COLUMN yuktira_numberrange.number_range_definitions."BlockAtExhaustion" IS 'Block assignment when max is reached';
COMMENT ON COLUMN yuktira_numberrange.number_range_definitions."MaxNumber" IS 'Maximum number before exhaustion';
