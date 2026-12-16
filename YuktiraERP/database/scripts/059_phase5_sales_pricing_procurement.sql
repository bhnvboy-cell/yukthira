-- 059_phase5_sales_pricing_procurement.sql
-- Phase 5: Rebates, Product Allocation/ATP, Sales Extras (Drop-Ship/Consignment/CPQ),
-- Procurement RFx/Bids, Value/Quantity Contracts, Punch-out Catalogs, and Supplier Evaluation.
-- Rollback notes:
--   DROP TABLE IF EXISTS supplier_evaluations;
--   DROP TABLE IF EXISTS procurement_contracts;
--   DROP TABLE IF EXISTS procurement_bids;
--   DROP TABLE IF EXISTS procurement_rfx;
--   DROP TABLE IF EXISTS sales_contract_schedules;
--   DROP TABLE IF EXISTS product_allocation_rules;
--   DROP TABLE IF EXISTS rebate_agreements;

CREATE TABLE IF NOT EXISTS rebate_agreements (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    agreement_number VARCHAR(60) NOT NULL,
    customer_code VARCHAR(120) NOT NULL,
    material_group VARCHAR(60) NOT NULL DEFAULT '*',
    rebate_percent NUMERIC(6,2) NOT NULL DEFAULT 0,
    accrued_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    settled_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    valid_from TIMESTAMPTZ NOT NULL,
    valid_to TIMESTAMPTZ NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_rebate_agreements_tenant_cust ON rebate_agreements (tenant_id, customer_code);

CREATE TABLE IF NOT EXISTS product_allocation_rules (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    material_code VARCHAR(60) NOT NULL,
    customer_group VARCHAR(60) NOT NULL DEFAULT '*',
    period VARCHAR(10) NOT NULL,
    allocated_qty NUMERIC(18,3) NOT NULL DEFAULT 0,
    consumed_qty NUMERIC(18,3) NOT NULL DEFAULT 0,
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_product_alloc_lookup ON product_allocation_rules (tenant_id, material_code, period);

CREATE TABLE IF NOT EXISTS sales_contract_schedules (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    document_number VARCHAR(60) NOT NULL,
    order_category VARCHAR(40) NOT NULL,
    customer_code VARCHAR(120) NOT NULL,
    material_code VARCHAR(60) NOT NULL,
    target_quantity NUMERIC(18,3) NOT NULL DEFAULT 0,
    released_quantity NUMERIC(18,3) NOT NULL DEFAULT 0,
    unit_price NUMERIC(18,2) NOT NULL DEFAULT 0,
    cpq_config_json TEXT NOT NULL DEFAULT '{}',
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS procurement_rfx (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    rfx_number VARCHAR(60) NOT NULL,
    title VARCHAR(200) NOT NULL,
    material_code VARCHAR(60) NOT NULL,
    quantity NUMERIC(18,3) NOT NULL DEFAULT 0,
    submission_deadline TIMESTAMPTZ NOT NULL,
    status VARCHAR(30) NOT NULL DEFAULT 'Open',
    awarded_vendor_code VARCHAR(60) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS procurement_bids (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    rfx_id UUID NOT NULL,
    vendor_code VARCHAR(60) NOT NULL,
    unit_price NUMERIC(18,2) NOT NULL,
    lead_time_days INT NOT NULL DEFAULT 7,
    quality_rating NUMERIC(5,2) NOT NULL DEFAULT 80,
    composite_score NUMERIC(6,2) NOT NULL DEFAULT 0,
    is_awarded BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_procurement_bids_rfx ON procurement_bids (tenant_id, rfx_id);

CREATE TABLE IF NOT EXISTS procurement_contracts (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    contract_number VARCHAR(60) NOT NULL,
    vendor_code VARCHAR(60) NOT NULL,
    contract_type VARCHAR(20) NOT NULL DEFAULT 'QUANTITY',
    target_amount_or_qty NUMERIC(18,2) NOT NULL DEFAULT 0,
    released_amount_or_qty NUMERIC(18,2) NOT NULL DEFAULT 0,
    punchout_catalog_url VARCHAR(500) NOT NULL DEFAULT '',
    status VARCHAR(30) NOT NULL DEFAULT 'Active',
    version INT NOT NULL DEFAULT 1,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS supplier_evaluations (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    vendor_code VARCHAR(60) NOT NULL,
    quality_score NUMERIC(5,2) NOT NULL,
    delivery_score NUMERIC(5,2) NOT NULL,
    price_score NUMERIC(5,2) NOT NULL,
    overall_score NUMERIC(5,2) NOT NULL,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    block_reason VARCHAR(200) NOT NULL DEFAULT '',
    evaluated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_supplier_eval_vendor ON supplier_evaluations (tenant_id, vendor_code);
