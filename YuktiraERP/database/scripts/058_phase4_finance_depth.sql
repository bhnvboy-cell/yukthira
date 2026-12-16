-- 058_phase4_finance_depth.sql
-- Phase 4: Parallel Ledgers, Bank Statement Import & Auto-Match, IFRS 15 Revenue Recognition,
-- IFRS 16 Lease Accounting, Fixed Asset Lifecycle Events, Financial Close Cockpit,
-- Consolidation Ownership/Goodwill/CTA, and Budget Commitments.
-- Rollback notes:
--   DROP TABLE IF EXISTS budget_commitments;
--   DROP TABLE IF EXISTS consolidation_rules;
--   DROP TABLE IF EXISTS close_cockpit_tasks;
--   DROP TABLE IF EXISTS fixed_asset_events;
--   DROP TABLE IF EXISTS lease_contracts;
--   DROP TABLE IF EXISTS revenue_obligations;
--   DROP TABLE IF EXISTS revenue_contracts;
--   DROP TABLE IF EXISTS parsed_bank_statement_lines;
--   DROP TABLE IF EXISTS bank_statement_imports;
--   DROP TABLE IF EXISTS ledger_postings;
--   DROP TABLE IF EXISTS ledger_groups;

CREATE TABLE IF NOT EXISTS ledger_groups (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    ledger_code VARCHAR(30) NOT NULL,
    name VARCHAR(100) NOT NULL,
    accounting_principle VARCHAR(40) NOT NULL DEFAULT 'IFRS',
    currency_type VARCHAR(20) NOT NULL DEFAULT 'COMPANY',
    currency_code VARCHAR(10) NOT NULL DEFAULT 'USD',
    is_leading BOOLEAN NOT NULL DEFAULT FALSE,
    closed_before_period VARCHAR(10) NOT NULL DEFAULT '',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_ledger_groups_tenant_code ON ledger_groups (tenant_id, ledger_code);

CREATE TABLE IF NOT EXISTS ledger_postings (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    ledger_code VARCHAR(30) NOT NULL,
    document_number VARCHAR(60) NOT NULL,
    posting_date TIMESTAMPTZ NOT NULL,
    fiscal_period VARCHAR(10) NOT NULL,
    account_code VARCHAR(40) NOT NULL,
    debit NUMERIC(18,2) NOT NULL DEFAULT 0,
    credit NUMERIC(18,2) NOT NULL DEFAULT 0,
    currency_code VARCHAR(10) NOT NULL DEFAULT 'USD',
    description VARCHAR(200) NOT NULL DEFAULT '',
    is_reversed BOOLEAN NOT NULL DEFAULT FALSE,
    reversal_document_number VARCHAR(60) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_ledger_postings_tenant_ledger_period ON ledger_postings (tenant_id, ledger_code, fiscal_period);

CREATE TABLE IF NOT EXISTS bank_statement_imports (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    format VARCHAR(20) NOT NULL,
    bank_account_number VARCHAR(80) NOT NULL,
    statement_reference VARCHAR(100) NOT NULL,
    statement_date TIMESTAMPTZ NOT NULL,
    opening_balance NUMERIC(18,2) NOT NULL DEFAULT 0,
    closing_balance NUMERIC(18,2) NOT NULL DEFAULT 0,
    line_count INT NOT NULL DEFAULT 0,
    matched_count INT NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS parsed_bank_statement_lines (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    statement_import_id UUID NOT NULL,
    value_date TIMESTAMPTZ NOT NULL,
    amount NUMERIC(18,2) NOT NULL,
    reference VARCHAR(120) NOT NULL DEFAULT '',
    counterparty VARCHAR(250) NOT NULL DEFAULT '',
    match_status VARCHAR(30) NOT NULL DEFAULT 'Unmatched',
    matched_document_number VARCHAR(60) NULL,
    match_confidence NUMERIC(5,2) NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_parsed_bank_stmt_lines_import ON parsed_bank_statement_lines (tenant_id, statement_import_id, match_status);

CREATE TABLE IF NOT EXISTS revenue_contracts (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    contract_number VARCHAR(60) NOT NULL,
    customer_name VARCHAR(150) NOT NULL,
    total_transaction_price NUMERIC(18,2) NOT NULL,
    recognized_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    deferred_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    start_date TIMESTAMPTZ NOT NULL,
    end_date TIMESTAMPTZ NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS revenue_obligations (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    contract_id UUID NOT NULL,
    description VARCHAR(150) NOT NULL,
    standalone_selling_price NUMERIC(18,2) NOT NULL,
    allocated_price NUMERIC(18,2) NOT NULL,
    recognition_pattern VARCHAR(20) NOT NULL DEFAULT 'OverTime',
    recognized_to_date NUMERIC(18,2) NOT NULL DEFAULT 0,
    is_satisfied BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS lease_contracts (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    lease_number VARCHAR(60) NOT NULL,
    lessor_name VARCHAR(150) NOT NULL,
    asset_description VARCHAR(150) NOT NULL,
    commencement_date TIMESTAMPTZ NOT NULL,
    term_months INT NOT NULL,
    monthly_payment NUMERIC(18,2) NOT NULL,
    annual_discount_rate NUMERIC(8,6) NOT NULL DEFAULT 0.05,
    initial_rou_asset NUMERIC(18,2) NOT NULL DEFAULT 0,
    remaining_rou_asset NUMERIC(18,2) NOT NULL DEFAULT 0,
    lease_liability NUMERIC(18,2) NOT NULL DEFAULT 0,
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS fixed_asset_events (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    asset_code VARCHAR(60) NOT NULL,
    depreciation_area VARCHAR(30) NOT NULL DEFAULT '01_IFRS',
    event_type VARCHAR(30) NOT NULL,
    event_date TIMESTAMPTZ NOT NULL,
    amount NUMERIC(18,2) NOT NULL,
    gain_or_loss NUMERIC(18,2) NOT NULL DEFAULT 0,
    target_plant_or_cost_center VARCHAR(60) NOT NULL DEFAULT '',
    notes VARCHAR(200) NOT NULL DEFAULT '',
    posted_document_number VARCHAR(60) NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS close_cockpit_tasks (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    fiscal_period VARCHAR(10) NOT NULL,
    task_code VARCHAR(40) NOT NULL,
    task_name VARCHAR(150) NOT NULL,
    depends_on_task_code VARCHAR(40) NOT NULL DEFAULT '',
    automation_type VARCHAR(40) NOT NULL DEFAULT 'MANUAL',
    owner VARCHAR(100) NOT NULL DEFAULT '',
    status VARCHAR(30) NOT NULL DEFAULT 'Pending',
    signed_off_by VARCHAR(100) NULL,
    signed_off_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_close_cockpit_period ON close_cockpit_tasks (tenant_id, fiscal_period, task_code);

CREATE TABLE IF NOT EXISTS consolidation_rules (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    group_code VARCHAR(40) NOT NULL,
    subsidiary_code VARCHAR(40) NOT NULL,
    ownership_percent NUMERIC(6,2) NOT NULL DEFAULT 100,
    method VARCHAR(20) NOT NULL DEFAULT 'FULL',
    goodwill_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    minority_interest_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    cta_adjustment NUMERIC(18,2) NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS budget_commitments (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    budget_version VARCHAR(30) NOT NULL DEFAULT 'V1',
    fiscal_year VARCHAR(10) NOT NULL,
    cost_center VARCHAR(40) NOT NULL,
    account_code VARCHAR(40) NOT NULL,
    budget_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    committed_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    actual_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    driver_formula VARCHAR(120) NOT NULL DEFAULT '',
    approval_status VARCHAR(30) NOT NULL DEFAULT 'Approved',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_budget_commitments_lookup ON budget_commitments (tenant_id, budget_version, fiscal_year, cost_center);
