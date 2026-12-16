-- 069_product_costing_close.sql
-- Wave 1D: Multi-level product cost roll-up, activity rates, production-order settlement,
-- variance lines and WIP balances. Schema-qualified PascalCase tables per EF conventions.
-- Rollback:
--   DROP TABLE IF EXISTS costing."WipBalances";
--   DROP TABLE IF EXISTS costing."CostVariances";
--   DROP TABLE IF EXISTS costing."CostSettlements";
--   DROP TABLE IF EXISTS costing."CostActivityRates";
--   DROP TABLE IF EXISTS costing."CostComponents";
--   DROP TABLE IF EXISTS costing."CostEstimates";
--   DROP SCHEMA IF EXISTS costing;

CREATE SCHEMA IF NOT EXISTS costing;

CREATE TABLE IF NOT EXISTS costing."CostEstimates" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "MaterialCode" varchar(60) NOT NULL DEFAULT '',
    "Plant" varchar(20) NOT NULL DEFAULT '',
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "CostingVersion" varchar(20) NOT NULL DEFAULT 'STD',
    "LotSize" numeric(18,4) NOT NULL DEFAULT 1,
    "MaterialCost" numeric(18,4) NOT NULL DEFAULT 0,
    "ConversionCost" numeric(18,4) NOT NULL DEFAULT 0,
    "StandardTotal" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(20) NOT NULL DEFAULT 'Estimated',
    "EffectiveFrom" timestamptz NOT NULL DEFAULT NOW(),
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_cost_estimates_tenant_material
    ON costing."CostEstimates" ("TenantId", "MaterialCode", "Plant", "CostingVersion");

CREATE TABLE IF NOT EXISTS costing."CostComponents" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "EstimateId" uuid NOT NULL,
    "Level" integer NOT NULL DEFAULT 0,
    "ParentMaterial" varchar(60) NOT NULL DEFAULT '',
    "ComponentMaterial" varchar(60) NOT NULL DEFAULT '',
    "CostElement" varchar(40) NOT NULL DEFAULT 'MATERIAL',
    "Quantity" numeric(18,6) NOT NULL DEFAULT 0,
    "UnitRate" numeric(18,6) NOT NULL DEFAULT 0,
    "ExtendedCost" numeric(18,4) NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_cost_components_tenant_estimate
    ON costing."CostComponents" ("TenantId", "EstimateId", "Level");

CREATE TABLE IF NOT EXISTS costing."CostActivityRates" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Plant" varchar(20) NOT NULL DEFAULT '',
    "CostCenter" varchar(30) NOT NULL DEFAULT '',
    "ActivityType" varchar(8) NOT NULL DEFAULT '',
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "RatePerUnit" numeric(18,6) NOT NULL DEFAULT 0,
    "ValidFrom" timestamptz NOT NULL DEFAULT NOW(),
    "ValidTo" timestamptz NOT NULL DEFAULT NOW(),
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_cost_activity_rates_tenant_cc
    ON costing."CostActivityRates" ("TenantId", "Plant", "CostCenter", "ActivityType");

CREATE TABLE IF NOT EXISTS costing."CostSettlements" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ProductionOrder" varchar(60) NOT NULL DEFAULT '',
    "Period" varchar(20) NOT NULL DEFAULT '',
    "LedgerCode" varchar(20) NOT NULL DEFAULT '',
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "StandardAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "ActualAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "VarianceAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "GoodQty" numeric(18,4) NOT NULL DEFAULT 0,
    "ScrapQty" numeric(18,4) NOT NULL DEFAULT 0,
    "IdempotencyKey" varchar(120) NOT NULL DEFAULT '',
    "PostingId" varchar(40) NULL,
    "Status" varchar(20) NOT NULL DEFAULT 'Settled',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_cost_settlements_tenant_idempotency
    ON costing."CostSettlements" ("TenantId", "IdempotencyKey");

CREATE TABLE IF NOT EXISTS costing."CostVariances" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "SettlementId" uuid NOT NULL,
    "Category" varchar(20) NOT NULL DEFAULT 'TOTAL',
    "StandardAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "ActualAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "VarianceAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(20) NOT NULL DEFAULT 'Posted'
);

CREATE TABLE IF NOT EXISTS costing."WipBalances" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ProductionOrder" varchar(60) NOT NULL DEFAULT '',
    "Period" varchar(20) NOT NULL DEFAULT '',
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "OpeningBalance" numeric(18,4) NOT NULL DEFAULT 0,
    "Debits" numeric(18,4) NOT NULL DEFAULT 0,
    "Credits" numeric(18,4) NOT NULL DEFAULT 0,
    "ClosingBalance" numeric(18,4) NOT NULL DEFAULT 0,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_wip_balances_tenant_order_period
    ON costing."WipBalances" ("TenantId", "ProductionOrder", "Period");
