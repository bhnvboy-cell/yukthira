-- 061_phase7_hr_payroll_crm_analytics.sql
-- Phase 7: HR Shifts/Expenses/Onboarding/LMS, Pluggable Country Payroll Packs (IN/SA/Generic),
-- CRM Marketing Journeys, Governed Semantic Layer, and Forecast Model Registry.
-- Rollback notes:
--   DROP TABLE IF EXISTS forecast_model_registries;
--   DROP TABLE IF EXISTS semantic_metric_definitions;
--   DROP TABLE IF EXISTS marketing_journeys;
--   DROP TABLE IF EXISTS payroll_pack_runs;
--   DROP TABLE IF EXISTS learning_records;
--   DROP TABLE IF EXISTS onboarding_checklists;
--   DROP TABLE IF EXISTS expense_claims;
--   DROP TABLE IF EXISTS shift_rosters;

CREATE TABLE IF NOT EXISTS shift_rosters (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    employee_code VARCHAR(60) NOT NULL,
    shift_name VARCHAR(40) NOT NULL DEFAULT 'DAY',
    shift_start_utc TIMESTAMPTZ NOT NULL,
    shift_end_utc TIMESTAMPTZ NOT NULL,
    regular_hours NUMERIC(8,2) NOT NULL DEFAULT 8,
    overtime_hours NUMERIC(8,2) NOT NULL DEFAULT 0,
    eval_status VARCHAR(30) NOT NULL DEFAULT 'Evaluated',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS expense_claims (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    employee_code VARCHAR(60) NOT NULL,
    policy_code VARCHAR(60) NOT NULL DEFAULT 'TRAVEL_STD',
    category VARCHAR(60) NOT NULL DEFAULT 'Travel',
    amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    currency VARCHAR(10) NOT NULL DEFAULT 'USD',
    ocr_extracted_text TEXT NOT NULL DEFAULT '',
    status VARCHAR(30) NOT NULL DEFAULT 'Submitted',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS onboarding_checklists (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    employee_code VARCHAR(60) NOT NULL,
    task_name VARCHAR(150) NOT NULL,
    owner_role VARCHAR(60) NOT NULL DEFAULT 'HR',
    due_date TIMESTAMPTZ NOT NULL,
    is_completed BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS learning_records (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    employee_code VARCHAR(60) NOT NULL,
    course_code VARCHAR(60) NOT NULL,
    course_title VARCHAR(150) NOT NULL,
    score NUMERIC(5,2) NOT NULL DEFAULT 0,
    completed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    expires_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS payroll_pack_runs (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    country_code VARCHAR(20) NOT NULL DEFAULT 'IN',
    period VARCHAR(10) NOT NULL,
    employee_code VARCHAR(60) NOT NULL,
    gross_pay NUMERIC(18,2) NOT NULL,
    employee_deductions NUMERIC(18,2) NOT NULL,
    employer_contributions NUMERIC(18,2) NOT NULL,
    net_pay NUMERIC(18,2) NOT NULL,
    retro_adjustment NUMERIC(18,2) NOT NULL DEFAULT 0,
    statutory_breakdown_json TEXT NOT NULL DEFAULT '{}',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_payroll_pack_period ON payroll_pack_runs (tenant_id, country_code, period);

CREATE TABLE IF NOT EXISTS marketing_journeys (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    journey_name VARCHAR(100) NOT NULL,
    segment_name VARCHAR(100) NOT NULL,
    channel VARCHAR(30) NOT NULL DEFAULT 'EMAIL',
    target_audience_count INT NOT NULL DEFAULT 0,
    sent_count INT NOT NULL DEFAULT 0,
    opened_count INT NOT NULL DEFAULT 0,
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS semantic_metric_definitions (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    metric_code VARCHAR(60) NOT NULL,
    display_name VARCHAR(150) NOT NULL,
    source_object VARCHAR(80) NOT NULL DEFAULT 'SalesOrders',
    aggregation VARCHAR(20) NOT NULL DEFAULT 'SUM',
    dimensions_csv VARCHAR(300) NOT NULL DEFAULT 'TenantId,Status',
    rls_role_scope VARCHAR(200) NOT NULL DEFAULT '*',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS forecast_model_registries (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    model_name VARCHAR(80) NOT NULL,
    algorithm VARCHAR(60) NOT NULL DEFAULT 'GradientBoostedTrend',
    model_version VARCHAR(20) NOT NULL DEFAULT '1.0.0',
    backtest_mae NUMERIC(18,4) NOT NULL DEFAULT 0,
    backtest_mape NUMERIC(10,4) NOT NULL DEFAULT 0,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    trained_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
