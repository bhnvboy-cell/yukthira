-- 070_ksa_payroll_rule_sets.sql
-- Wave 1D: Versioned country payroll rule sets for KSA/Gulf (GOSI, EOSB, WPS),
-- payroll run ledger, EOSB accruals and WPS batch artefacts. Approved rule sets are
-- immutable by convention; new versions supersede originals.
-- Rollback:
--   DROP TABLE IF EXISTS tax."PayrollTaxRules";
--   DROP TABLE IF EXISTS people."WpsBatches";
--   DROP TABLE IF EXISTS people."EosbAccruals";
--   DROP TABLE IF EXISTS people."PayrollRunLines";
--   DROP TABLE IF EXISTS people."PayrollRuns";
--   DROP TABLE IF EXISTS people."CountryRuleSets";
--   DROP SCHEMA IF EXISTS people;
--   DROP SCHEMA IF EXISTS tax;

CREATE SCHEMA IF NOT EXISTS people;
CREATE SCHEMA IF NOT EXISTS tax;

CREATE TABLE IF NOT EXISTS people."CountryRuleSets" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Country" varchar(3) NOT NULL DEFAULT '',
    "RuleVersion" varchar(20) NOT NULL DEFAULT '',
    "EffectiveFrom" timestamptz NOT NULL DEFAULT NOW(),
    "EffectiveTo" timestamptz NOT NULL DEFAULT NOW(),
    "ApprovalStatus" varchar(20) NOT NULL DEFAULT 'Approved',
    "SourceReference" varchar(200) NOT NULL DEFAULT '',
    "Checksum" varchar(64) NOT NULL DEFAULT '',
    "RuleJson" text NOT NULL DEFAULT '{}',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_country_rule_sets_tenant_country_version
    ON people."CountryRuleSets" ("TenantId", "Country", "RuleVersion");

CREATE TABLE IF NOT EXISTS people."PayrollRuns" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Country" varchar(3) NOT NULL DEFAULT '',
    "Period" varchar(10) NOT NULL DEFAULT '',
    "RuleSetVersion" varchar(20) NOT NULL DEFAULT '',
    "InputHash" varchar(64) NOT NULL DEFAULT '',
    "GrossTotal" numeric(18,4) NOT NULL DEFAULT 0,
    "DeductionTotal" numeric(18,4) NOT NULL DEFAULT 0,
    "NetTotal" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(20) NOT NULL DEFAULT 'Released',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_payroll_runs_tenant_inputhash
    ON people."PayrollRuns" ("TenantId", "InputHash");

CREATE TABLE IF NOT EXISTS people."PayrollRunLines" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "EmployeeId" varchar(60) NOT NULL DEFAULT '',
    "LineCode" varchar(40) NOT NULL DEFAULT '',
    "Basis" numeric(18,4) NOT NULL DEFAULT 0,
    "Rate" numeric(18,6) NOT NULL DEFAULT 0,
    "Amount" numeric(18,4) NOT NULL DEFAULT 0,
    "EmployeeOrEmployer" varchar(20) NOT NULL DEFAULT 'EMPLOYEE',
    "Currency" varchar(3) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_payroll_run_lines_tenant_run
    ON people."PayrollRunLines" ("TenantId", "RunId", "EmployeeId");

CREATE TABLE IF NOT EXISTS people."EosbAccruals" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "EmployeeId" varchar(60) NOT NULL DEFAULT '',
    "ServiceFrom" timestamptz NOT NULL DEFAULT NOW(),
    "ServiceTo" timestamptz NOT NULL DEFAULT NOW(),
    "YearsOfService" numeric(18,4) NOT NULL DEFAULT 0,
    "LastWage" numeric(18,4) NOT NULL DEFAULT 0,
    "AccrualAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "TerminationType" varchar(20) NOT NULL DEFAULT 'RESIGNATION',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_eosb_accruals_tenant_employee
    ON people."EosbAccruals" ("TenantId", "EmployeeId");

CREATE TABLE IF NOT EXISTS people."WpsBatches" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "FormatVersion" varchar(20) NOT NULL DEFAULT 'SIF',
    "RecordCount" integer NOT NULL DEFAULT 0,
    "FileHash" varchar(64) NOT NULL DEFAULT '',
    "Status" varchar(20) NOT NULL DEFAULT 'Generated',
    "BankFilePayload" text NOT NULL DEFAULT '',
    "Version" integer NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS tax."PayrollTaxRules" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Country" varchar(3) NOT NULL DEFAULT '',
    "RuleSetVersion" varchar(20) NOT NULL DEFAULT '',
    "LineCode" varchar(40) NOT NULL DEFAULT '',
    "Category" varchar(20) NOT NULL DEFAULT 'GOSI',
    "Rate" numeric(18,6) NOT NULL DEFAULT 0,
    "Cap" numeric(18,4) NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_payroll_tax_rules_tenant_country
    ON tax."PayrollTaxRules" ("TenantId", "Country", "RuleSetVersion", "LineCode");

-- Seed an approved KSA rule set for the demo tenant (2025 GOSI parameters).
INSERT INTO people."CountryRuleSets"
    ("Id", "TenantId", "Country", "RuleVersion", "EffectiveFrom", "EffectiveTo",
     "ApprovalStatus", "SourceReference", "Checksum", "RuleJson")
VALUES (
    gen_random_uuid(),
    '00000000-0000-0000-0000-000000000001',
    'SAU',
    'KSA-2025',
    '2025-01-01T00:00:00Z',
    '2030-12-31T23:59:59Z',
    'Approved',
    'GOSI 2025 / Saudi Labor Law EOSB / SAMA WPS',
    encode(sha256(convert_to('{"currency":"SAR","gosiEmployeeRate":0.0975,"gosiEmployerRate":0.1175,"gosiExpatEmployerRate":0.02,"gosiCap":45000,"eosbFirst5YearsFactor":0.5,"eosbAfter5YearsFactor":1.0}','UTF8')),'hex'),
    '{"currency":"SAR","gosiEmployeeRate":0.0975,"gosiEmployerRate":0.1175,"gosiExpatEmployerRate":0.02,"gosiCap":45000,"eosbFirst5YearsFactor":0.5,"eosbAfter5YearsFactor":1.0}'
)
ON CONFLICT ("TenantId", "Country", "RuleVersion") DO NOTHING;
