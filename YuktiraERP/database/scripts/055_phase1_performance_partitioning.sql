-- =============================================================================
-- 055_phase1_performance_partitioning.sql
-- Phase 1 Scale & Performance:
--   1. Composite tenant-scoped indexes on hot ERP tables
--   2. Monthly RANGE-partitioned archive/scale tables for journal lines,
--      stock movements, and audit logs
--   3. Materialized view mv_trial_balance_monthly for fast 20M-row reporting
--
-- Rollback:
--   DROP MATERIALIZED VIEW IF EXISTS mv_trial_balance_monthly;
--   DROP TABLE IF EXISTS journal_lines_partitioned CASCADE;
--   DROP TABLE IF EXISTS stock_movements_partitioned CASCADE;
--   DROP TABLE IF EXISTS audit_log_partitioned CASCADE;
-- =============================================================================

-- 1. Composite tenant-scoped indexes (safe IF NOT EXISTS)
CREATE INDEX IF NOT EXISTS "IX_MaterialMasters_TenantId_Code" ON "MaterialMasters" ("TenantId", "Code");
CREATE INDEX IF NOT EXISTS "IX_Customers_TenantId_Code" ON "Customers" ("TenantId", "Code");
CREATE INDEX IF NOT EXISTS "IX_Vendors_TenantId_Code" ON "Vendors" ("TenantId", "Code");
CREATE INDEX IF NOT EXISTS "IX_SalesOrders_TenantId_Status" ON "SalesOrders" ("TenantId", "Status");
CREATE INDEX IF NOT EXISTS "IX_PurchaseOrders_TenantId_Status" ON "PurchaseOrders" ("TenantId", "Status");
CREATE INDEX IF NOT EXISTS "IX_StockBalances_TenantId_MaterialCode" ON "StockBalances" ("TenantId", "MaterialCode");
CREATE INDEX IF NOT EXISTS "IX_GeneralLedgerEntries_TenantId_EntryDate" ON "GeneralLedgerEntries" ("TenantId", "EntryDate" DESC);
CREATE INDEX IF NOT EXISTS "IX_APEntries_TenantId_Status" ON "APEntries" ("TenantId", "Status");
CREATE INDEX IF NOT EXISTS "IX_AREntries_TenantId_Status" ON "AREntries" ("TenantId", "Status");

-- 2. Monthly RANGE-partitioned tables for high-volume append workloads
CREATE TABLE IF NOT EXISTS journal_lines_partitioned (
    id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    document_number text NOT NULL,
    entry_date timestamptz NOT NULL,
    account_code text NOT NULL,
    debit numeric(18,2) NOT NULL DEFAULT 0,
    credit numeric(18,2) NOT NULL DEFAULT 0,
    period text NOT NULL,
    PRIMARY KEY (id, entry_date)
) PARTITION BY RANGE (entry_date);

CREATE TABLE IF NOT EXISTS journal_lines_2026_12 PARTITION OF journal_lines_partitioned
    FOR VALUES FROM ('2026-12-01') TO ('2027-01-01');
CREATE TABLE IF NOT EXISTS journal_lines_default PARTITION OF journal_lines_partitioned DEFAULT;
CREATE INDEX IF NOT EXISTS ix_jl_part_tenant_date ON journal_lines_partitioned (tenant_id, entry_date);

CREATE TABLE IF NOT EXISTS stock_movements_partitioned (
    id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    document_number text NOT NULL,
    movement_type text NOT NULL,
    material_code text NOT NULL,
    quantity numeric(18,4) NOT NULL,
    posting_date timestamptz NOT NULL,
    PRIMARY KEY (id, posting_date)
) PARTITION BY RANGE (posting_date);

CREATE TABLE IF NOT EXISTS stock_movements_2026_12 PARTITION OF stock_movements_partitioned
    FOR VALUES FROM ('2026-12-01') TO ('2027-01-01');
CREATE TABLE IF NOT EXISTS stock_movements_default PARTITION OF stock_movements_partitioned DEFAULT;
CREATE INDEX IF NOT EXISTS ix_sm_part_tenant_date ON stock_movements_partitioned (tenant_id, posting_date);

CREATE TABLE IF NOT EXISTS audit_log_partitioned (
    id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    actor text NOT NULL,
    action_type text NOT NULL,
    entity_name text NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (id, created_at)
) PARTITION BY RANGE (created_at);

CREATE TABLE IF NOT EXISTS audit_log_2026_12 PARTITION OF audit_log_partitioned
    FOR VALUES FROM ('2026-12-01') TO ('2027-01-01');
CREATE TABLE IF NOT EXISTS audit_log_default PARTITION OF audit_log_partitioned DEFAULT;
CREATE INDEX IF NOT EXISTS ix_audit_part_tenant_date ON audit_log_partitioned (tenant_id, created_at);

-- 3. Materialized view for fast Trial Balance aggregation over large GL datasets
CREATE MATERIALIZED VIEW IF NOT EXISTS mv_trial_balance_monthly AS
SELECT
    "TenantId" AS tenant_id,
    "Period" AS period,
    "AccountCode" AS account_code,
    MAX("AccountName") AS account_name,
    SUM("Debit") AS total_debit,
    SUM("Credit") AS total_credit,
    SUM("Debit") - SUM("Credit") AS net_balance
FROM "GeneralLedgerEntries"
GROUP BY "TenantId", "Period", "AccountCode";

CREATE UNIQUE INDEX IF NOT EXISTS ix_mv_tb_monthly_pk
    ON mv_trial_balance_monthly (tenant_id, period, account_code);
