-- =============================================================================
-- 053_sap_enterprise_controls.sql
-- Adds configurable OBYC/VKOA Account Determination rules and Enterprise Org
-- Structure (Company Code -> Plant -> Storage Location -> Sales/Purchasing Org).
-- =============================================================================

CREATE TABLE IF NOT EXISTS "AccountDeterminationRules" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" timestamp with time zone NULL,
    "TenantId" uuid NOT NULL,
    "TransactionKey" text NOT NULL DEFAULT '',
    "ValuationClass" text NOT NULL DEFAULT '*',
    "AccountCode" text NOT NULL DEFAULT '',
    "Description" text NOT NULL DEFAULT '',
    "IsActive" boolean NOT NULL DEFAULT true
);

CREATE TABLE IF NOT EXISTS "OrgStructures" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" timestamp with time zone NULL,
    "TenantId" uuid NOT NULL,
    "CompanyCode" text NOT NULL DEFAULT '1000',
    "CompanyName" text NOT NULL DEFAULT '',
    "PlantCode" text NOT NULL DEFAULT 'PL01',
    "StorageLocation" text NOT NULL DEFAULT '0001',
    "SalesOrg" text NOT NULL DEFAULT 'SO01',
    "PurchasingOrg" text NOT NULL DEFAULT 'PO01',
    "Currency" text NOT NULL DEFAULT 'USD',
    "IsActive" boolean NOT NULL DEFAULT true
);
