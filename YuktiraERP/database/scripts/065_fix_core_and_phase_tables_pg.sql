-- 065_fix_core_and_phase_tables_pg.sql
-- Fixes yuktira_core.users.MustChangePassword, yuktira_mm.material_masters.TenantId,
-- and ensures EF Core PascalCase tables exist for Phase 3-8 Enterprise endpoints.

ALTER TABLE IF EXISTS yuktira_core.users ADD COLUMN IF NOT EXISTS "MustChangePassword" boolean NOT NULL DEFAULT false;
ALTER TABLE IF EXISTS yuktira_mm.material_masters ADD COLUMN IF NOT EXISTS "TenantId" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000001';

CREATE TABLE IF NOT EXISTS "TenantIdentityProviders" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ProviderType" text NOT NULL DEFAULT 'OIDC',
    "Name" text NOT NULL DEFAULT '',
    "IssuerOrEntityId" text NOT NULL DEFAULT '',
    "ClientIdOrSsoUrl" text NOT NULL DEFAULT '',
    "EncryptedClientSecretOrCert" text NOT NULL DEFAULT '',
    "GroupRoleMappingJson" text NOT NULL DEFAULT '{}',
    "JitProvisioningEnabled" boolean NOT NULL DEFAULT true,
    "EnforceMfa" boolean NOT NULL DEFAULT false,
    "EnforcedRolesCsv" text NOT NULL DEFAULT 'SUPER_ADMIN,ADMIN',
    "IsEnabled" boolean NOT NULL DEFAULT true,
    "AllowedCorsOriginsCsv" text NOT NULL DEFAULT '',
    "AllowedIpCidrsCsv" text NOT NULL DEFAULT '',
    "RateLimitPerMinute" integer NOT NULL DEFAULT 300,
    "Version" integer NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS "OrgAuthorizationRules" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RoleName" text NOT NULL DEFAULT '',
    "Username" text NULL,
    "CompanyCode" text NOT NULL DEFAULT '*',
    "Plant" text NOT NULL DEFAULT '*',
    "Warehouse" text NOT NULL DEFAULT '*',
    "CostCenter" text NOT NULL DEFAULT '*',
    "SalesOrg" text NOT NULL DEFAULT '*',
    "MaskedFieldsCsv" text NOT NULL DEFAULT '',
    "IsActive" boolean NOT NULL DEFAULT true,
    "Version" integer NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS "LedgerGroups" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "LedgerCode" text NOT NULL DEFAULT '0L',
    "Name" text NOT NULL DEFAULT 'IFRS Leading Ledger',
    "AccountingPrinciple" text NOT NULL DEFAULT 'IFRS',
    "CurrencyType" text NOT NULL DEFAULT 'COMPANY',
    "CurrencyCode" text NOT NULL DEFAULT 'USD',
    "IsLeading" boolean NOT NULL DEFAULT false,
    "ClosedBeforePeriod" text NOT NULL DEFAULT '',
    "IsActive" boolean NOT NULL DEFAULT true
);

CREATE TABLE IF NOT EXISTS "LedgerPostings" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "LedgerCode" text NOT NULL DEFAULT '0L',
    "DocumentNumber" text NOT NULL DEFAULT '',
    "PostingDate" timestamptz NOT NULL DEFAULT NOW(),
    "FiscalPeriod" text NOT NULL DEFAULT '',
    "AccountCode" text NOT NULL DEFAULT '',
    "Debit" numeric NOT NULL DEFAULT 0,
    "Credit" numeric NOT NULL DEFAULT 0,
    "CurrencyCode" text NOT NULL DEFAULT 'USD',
    "Description" text NOT NULL DEFAULT '',
    "IsReversed" boolean NOT NULL DEFAULT false,
    "ReversalDocumentNumber" text NULL
);

CREATE TABLE IF NOT EXISTS "BudgetCommitments" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "BudgetVersion" text NOT NULL DEFAULT 'V1',
    "FiscalYear" text NOT NULL DEFAULT '2026',
    "CostCenter" text NOT NULL DEFAULT '',
    "AccountCode" text NOT NULL DEFAULT '',
    "BudgetAmount" numeric NOT NULL DEFAULT 0,
    "CommittedAmount" numeric NOT NULL DEFAULT 0,
    "ActualAmount" numeric NOT NULL DEFAULT 0,
    "DriverFormula" text NOT NULL DEFAULT '',
    "ApprovalStatus" text NOT NULL DEFAULT 'Approved'
);

CREATE TABLE IF NOT EXISTS "RebateAgreements" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "AgreementNumber" text NOT NULL DEFAULT '',
    "CustomerCode" text NOT NULL DEFAULT '',
    "MaterialGroup" text NOT NULL DEFAULT '*',
    "RebatePercent" numeric NOT NULL DEFAULT 0,
    "AccruedAmount" numeric NOT NULL DEFAULT 0,
    "SettledAmount" numeric NOT NULL DEFAULT 0,
    "ValidFrom" timestamptz NOT NULL DEFAULT NOW(),
    "ValidTo" timestamptz NOT NULL DEFAULT NOW(),
    "Status" text NOT NULL DEFAULT 'Active',
    "Version" integer NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS "ProductCostEstimates" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "MaterialCode" text NOT NULL DEFAULT '',
    "CostingVariant" text NOT NULL DEFAULT 'STD',
    "MaterialCost" numeric NOT NULL DEFAULT 0,
    "LaborAndOverheadCost" numeric NOT NULL DEFAULT 0,
    "CoProductCredit" numeric NOT NULL DEFAULT 0,
    "StandardTotalCost" numeric NOT NULL DEFAULT 0,
    "ActualTotalCost" numeric NOT NULL DEFAULT 0,
    "PriceVariance" numeric NOT NULL DEFAULT 0,
    "UsageVariance" numeric NOT NULL DEFAULT 0,
    "LotSizeVariance" numeric NOT NULL DEFAULT 0,
    "ScrapVariance" numeric NOT NULL DEFAULT 0,
    "WipAmount" numeric NOT NULL DEFAULT 0,
    "IsSettled" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS "PayrollPackRuns" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "CountryCode" text NOT NULL DEFAULT 'IN',
    "Period" text NOT NULL DEFAULT '2026-12',
    "EmployeeCode" text NOT NULL DEFAULT '',
    "GrossPay" numeric NOT NULL DEFAULT 0,
    "EmployeeDeductions" numeric NOT NULL DEFAULT 0,
    "EmployerContributions" numeric NOT NULL DEFAULT 0,
    "NetPay" numeric NOT NULL DEFAULT 0,
    "RetroAdjustment" numeric NOT NULL DEFAULT 0,
    "StatutoryBreakdownJson" text NOT NULL DEFAULT '{}'
);
