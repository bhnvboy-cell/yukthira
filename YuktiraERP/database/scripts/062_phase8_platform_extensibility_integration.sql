-- 062_phase8_platform_extensibility_integration.sql
-- Phase 8: Key-User Custom Fields & Values, Integration Connector Catalog & Credentials Vault,
-- Outbound Event Subscriptions (Webhook/RabbitMQ/Kafka), and DB Translation Overrides.
-- Rollback notes:
--   DROP TABLE IF EXISTS tenant_translation_overrides;
--   DROP TABLE IF EXISTS outbound_event_subscriptions;
--   DROP TABLE IF EXISTS integration_connector_configs;
--   DROP TABLE IF EXISTS custom_field_values;
--   DROP TABLE IF EXISTS custom_entity_fields;

CREATE TABLE IF NOT EXISTS custom_entity_fields (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    target_entity VARCHAR(80) NOT NULL,
    field_name VARCHAR(80) NOT NULL,
    field_label VARCHAR(120) NOT NULL,
    data_type VARCHAR(20) NOT NULL DEFAULT 'TEXT',
    validation_regex VARCHAR(300) NOT NULL DEFAULT '',
    derivation_formula VARCHAR(300) NOT NULL DEFAULT '',
    is_required BOOLEAN NOT NULL DEFAULT FALSE,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_custom_entity_fields ON custom_entity_fields (tenant_id, target_entity, field_name);

CREATE TABLE IF NOT EXISTS custom_field_values (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    target_entity VARCHAR(80) NOT NULL,
    record_id UUID NOT NULL,
    field_name VARCHAR(80) NOT NULL,
    value TEXT NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_custom_field_values_record ON custom_field_values (tenant_id, target_entity, record_id);

CREATE TABLE IF NOT EXISTS integration_connector_configs (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    connector_code VARCHAR(60) NOT NULL,
    display_name VARCHAR(120) NOT NULL,
    category VARCHAR(40) NOT NULL DEFAULT 'ERP',
    encrypted_credentials_json TEXT NOT NULL DEFAULT '',
    mapping_json TEXT NOT NULL DEFAULT '{}',
    is_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    dead_letter_count INT NOT NULL DEFAULT 0,
    last_sync_at_utc TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_integration_connector_tenant ON integration_connector_configs (tenant_id, connector_code);

CREATE TABLE IF NOT EXISTS outbound_event_subscriptions (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    event_type VARCHAR(100) NOT NULL,
    transport_type VARCHAR(30) NOT NULL DEFAULT 'WEBHOOK',
    endpoint_or_topic VARCHAR(500) NOT NULL,
    ordering_key_field VARCHAR(80) NOT NULL DEFAULT 'TenantId',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);

CREATE TABLE IF NOT EXISTS tenant_translation_overrides (
    id UUID PRIMARY KEY,
    tenant_id UUID NOT NULL,
    language_code VARCHAR(10) NOT NULL,
    resource_key VARCHAR(150) NOT NULL,
    translated_value TEXT NOT NULL,
    is_rtl BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_tenant_translations ON tenant_translation_overrides (tenant_id, language_code, resource_key);
