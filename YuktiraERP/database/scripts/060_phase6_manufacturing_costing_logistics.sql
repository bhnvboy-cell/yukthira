-- 060_phase6_manufacturing_costing_logistics.sql
-- Phase 6: Product Costing, Variant Configuration, Engineering Change Management (ECR/ECO),
-- Kanban, Serialization & EPCIS 2.0, Freight/TMS, S&OP Demand Planning, and MES Outbox Idempotency.
-- Rollback notes:
--   DROP TABLE IF EXISTS mes_outbox_syncs;
--   DROP TABLE IF EXISTS demand_plans;
--   DROP TABLE IF EXISTS freight_orders;
--   DROP TABLE IF EXISTS serialization_epcis_events;
--   DROP TABLE IF EXISTS kanban_control_cycles;
--   DROP TABLE IF EXISTS engineering_change_orders;
--   DROP TABLE IF EXISTS variant_classes;
--   DROP TABLE IF EXISTS product_cost_estimates;

CREATE TABLE IF NOT EXISTS product_cost_estimates (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    material_code VARCHAR(60) NOT NULL,
    costing_variant VARCHAR(20) NOT NULL DEFAULT 'STD',
    material_cost NUMERIC(18,2) NOT NULL DEFAULT 0,
    labor_and_overhead_cost NUMERIC(18,2) NOT NULL DEFAULT 0,
    co_product_credit NUMERIC(18,2) NOT NULL DEFAULT 0,
    standard_total_cost NUMERIC(18,2) NOT NULL DEFAULT 0,
    actual_total_cost NUMERIC(18,2) NOT NULL DEFAULT 0,
    price_variance NUMERIC(18,2) NOT NULL DEFAULT 0,
    usage_variance NUMERIC(18,2) NOT NULL DEFAULT 0,
    lot_size_variance NUMERIC(18,2) NOT NULL DEFAULT 0,
    scrap_variance NUMERIC(18,2) NOT NULL DEFAULT 0,
    wip_amount NUMERIC(18,2) NOT NULL DEFAULT 0,
    is_settled BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS variant_classes (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    class_code VARCHAR(60) NOT NULL,
    class_name VARCHAR(150) NOT NULL,
    characteristics_json TEXT NOT NULL DEFAULT '{}',
    dependencies_json TEXT NOT NULL DEFAULT '[]',
    base_price NUMERIC(18,2) NOT NULL DEFAULT 0,
    option_surcharge NUMERIC(18,2) NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS engineering_change_orders (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    change_number VARCHAR(60) NOT NULL,
    stage VARCHAR(30) NOT NULL DEFAULT 'ECR_Draft',
    target_material_code VARCHAR(60) NOT NULL,
    bom_version VARCHAR(40) NOT NULL DEFAULT 'V1',
    routing_version VARCHAR(40) NOT NULL DEFAULT 'R1',
    effectivity_date TIMESTAMPTZ NOT NULL,
    description VARCHAR(300) NOT NULL DEFAULT '',
    attachment_url VARCHAR(500) NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS kanban_control_cycles (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    cycle_code VARCHAR(60) NOT NULL,
    material_code VARCHAR(60) NOT NULL,
    supply_area VARCHAR(60) NOT NULL,
    number_of_cards INT NOT NULL DEFAULT 3,
    quantity_per_container NUMERIC(18,3) NOT NULL DEFAULT 0,
    signal_status VARCHAR(30) NOT NULL DEFAULT 'Full',
    last_triggered_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS serialization_epcis_events (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    gtin_or_material VARCHAR(60) NOT NULL,
    serial_number VARCHAR(80) NOT NULL,
    batch_number VARCHAR(60) NOT NULL DEFAULT '',
    sscc_code VARCHAR(30) NOT NULL DEFAULT '',
    event_type VARCHAR(40) NOT NULL DEFAULT 'ObjectEvent',
    biz_step VARCHAR(60) NOT NULL DEFAULT 'commissioning',
    disposition VARCHAR(60) NOT NULL DEFAULT 'active',
    epcis2_json_ld TEXT NOT NULL DEFAULT '{}',
    event_time_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_epcis_serial ON serialization_epcis_events (tenant_id, serial_number);

CREATE TABLE IF NOT EXISTS freight_orders (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    shipment_number VARCHAR(60) NOT NULL,
    carrier_code VARCHAR(60) NOT NULL,
    route_name VARCHAR(100) NOT NULL DEFAULT '',
    origin VARCHAR(100) NOT NULL DEFAULT '',
    destination VARCHAR(100) NOT NULL DEFAULT '',
    freight_cost NUMERIC(18,2) NOT NULL DEFAULT 0,
    tracking_status VARCHAR(40) NOT NULL DEFAULT 'Planned',
    is_settled BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS demand_plans (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    scenario_name VARCHAR(40) NOT NULL DEFAULT 'BASE',
    material_code VARCHAR(60) NOT NULL,
    period VARCHAR(10) NOT NULL,
    statistical_baseline_qty NUMERIC(18,3) NOT NULL DEFAULT 0,
    manual_override_qty NUMERIC(18,3) NOT NULL DEFAULT 0,
    consensus_qty NUMERIC(18,3) NOT NULL DEFAULT 0,
    required_capacity_hours NUMERIC(18,2) NOT NULL DEFAULT 0,
    is_published_to_mrp BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS mes_outbox_syncs (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    idempotency_key VARCHAR(120) NOT NULL,
    event_type VARCHAR(40) NOT NULL,
    reference_number VARCHAR(60) NOT NULL DEFAULT '',
    payload_json TEXT NOT NULL DEFAULT '{}',
    status VARCHAR(30) NOT NULL DEFAULT 'Processed',
    processed_at_utc TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_mes_outbox_idempotency ON mes_outbox_syncs (tenant_id, idempotency_key);
