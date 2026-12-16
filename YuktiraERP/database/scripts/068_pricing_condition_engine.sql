-- 068_pricing_condition_engine.sql
-- Wave 1D: Deterministic pricing condition engine (access sequences, condition records,
-- scales, price traces, rebate accruals). Tables are schema-qualified and PascalCase to
-- match EF Core conventions used by Phase 3-8 entities.
-- Rollback:
--   DROP TABLE IF EXISTS pricing."RebateAccruals";
--   DROP TABLE IF EXISTS pricing."PriceTraces";
--   DROP TABLE IF EXISTS pricing."PriceRequests";
--   DROP TABLE IF EXISTS pricing."ConditionScales";
--   DROP TABLE IF EXISTS pricing."ConditionRecords";
--   DROP TABLE IF EXISTS pricing."AccessSteps";
--   DROP TABLE IF EXISTS pricing."AccessSequences";
--   DROP TABLE IF EXISTS pricing."ConditionTypes";
--   DROP SCHEMA IF EXISTS pricing;

CREATE SCHEMA IF NOT EXISTS pricing;

CREATE TABLE IF NOT EXISTS pricing."ConditionTypes" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Code" varchar(8) NOT NULL DEFAULT '',
    "Description" varchar(120) NOT NULL DEFAULT '',
    "CalculationType" varchar(20) NOT NULL DEFAULT 'AMOUNT',
    "Polarity" varchar(20) NOT NULL DEFAULT 'ADDITIVE',
    "ScaleBasis" varchar(20) NOT NULL DEFAULT 'VALUE',
    "RoundingMode" varchar(20) NOT NULL DEFAULT 'HALF_UP',
    "Statistical" boolean NOT NULL DEFAULT false,
    "AccountKey" varchar(4) NOT NULL DEFAULT '',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_condition_types_tenant_code
    ON pricing."ConditionTypes" ("TenantId", "Code");

CREATE TABLE IF NOT EXISTS pricing."AccessSequences" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Code" varchar(20) NOT NULL DEFAULT '',
    "Priority" integer NOT NULL DEFAULT 100,
    "Active" boolean NOT NULL DEFAULT true,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_access_sequences_tenant_code
    ON pricing."AccessSequences" ("TenantId", "Code");

CREATE TABLE IF NOT EXISTS pricing."AccessSteps" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "SequenceId" uuid NOT NULL,
    "StepNo" integer NOT NULL DEFAULT 0,
    "ConditionTypeCode" varchar(8) NOT NULL DEFAULT '',
    "FieldSetCsv" varchar(400) NOT NULL DEFAULT 'MaterialCode,CustomerCode',
    "ExclusiveAccess" boolean NOT NULL DEFAULT false,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_access_steps_tenant_sequence_step
    ON pricing."AccessSteps" ("TenantId", "SequenceId", "StepNo");

CREATE TABLE IF NOT EXISTS pricing."ConditionRecords" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ConditionTypeCode" varchar(8) NOT NULL DEFAULT '',
    "SequenceCode" varchar(20) NOT NULL DEFAULT '',
    "Priority" integer NOT NULL DEFAULT 100,
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "Uom" varchar(6) NOT NULL DEFAULT '',
    "ValidFrom" timestamptz NOT NULL DEFAULT NOW(),
    "ValidTo" timestamptz NOT NULL DEFAULT NOW(),
    "CustomerCode" varchar(120) NOT NULL DEFAULT '*',
    "CustomerGroup" varchar(60) NOT NULL DEFAULT '*',
    "MaterialCode" varchar(60) NOT NULL DEFAULT '*',
    "MaterialGroup" varchar(60) NOT NULL DEFAULT '*',
    "SalesOrg" varchar(30) NOT NULL DEFAULT '*',
    "DistributionChannel" varchar(30) NOT NULL DEFAULT '*',
    "Plant" varchar(30) NOT NULL DEFAULT '*',
    "Rate" numeric(18,6) NOT NULL DEFAULT 0,
    "Amount" numeric(18,6) NOT NULL DEFAULT 0,
    "PercentageValue" numeric(18,6) NOT NULL DEFAULT 0,
    "PerUnit" numeric(18,6) NOT NULL DEFAULT 0,
    "Status" varchar(20) NOT NULL DEFAULT 'Active',
    "DeletedAt" timestamptz NULL,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_condition_records_tenant_type_valid
    ON pricing."ConditionRecords" ("TenantId", "ConditionTypeCode", "ValidFrom", "ValidTo");
CREATE INDEX IF NOT EXISTS ix_condition_records_tenant_material_customer
    ON pricing."ConditionRecords" ("TenantId", "MaterialCode", "CustomerCode");

CREATE TABLE IF NOT EXISTS pricing."ConditionScales" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RecordId" uuid NOT NULL,
    "FromQuantity" numeric(18,6) NOT NULL DEFAULT 0,
    "Rate" numeric(18,6) NOT NULL DEFAULT 0,
    "Amount" numeric(18,6) NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_condition_scales_tenant_record
    ON pricing."ConditionScales" ("TenantId", "RecordId", "FromQuantity");

CREATE TABLE IF NOT EXISTS pricing."PriceRequests" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "IdempotencyKey" varchar(120) NOT NULL DEFAULT '',
    "RequestHash" varchar(64) NOT NULL DEFAULT '',
    "OrderContextJson" text NOT NULL DEFAULT '{}',
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "NetAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_price_requests_tenant_idempotency
    ON pricing."PriceRequests" ("TenantId", "IdempotencyKey");

CREATE TABLE IF NOT EXISTS pricing."PriceTraces" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RequestId" uuid NOT NULL,
    "Step" integer NOT NULL DEFAULT 0,
    "ConditionType" varchar(8) NOT NULL DEFAULT '',
    "RecordId" uuid NULL,
    "Base" numeric(18,6) NOT NULL DEFAULT 0,
    "Rate" numeric(18,6) NOT NULL DEFAULT 0,
    "Amount" numeric(18,6) NOT NULL DEFAULT 0,
    "Currency" varchar(3) NOT NULL DEFAULT '',
    "BeforeAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "AfterAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "SkipReason" varchar(200) NULL
);
CREATE INDEX IF NOT EXISTS ix_price_traces_tenant_request_step
    ON pricing."PriceTraces" ("TenantId", "RequestId", "Step");

CREATE TABLE IF NOT EXISTS pricing."RebateAccruals" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "AgreementId" uuid NOT NULL,
    "SourceInvoiceId" uuid NULL,
    "EligibleNet" numeric(18,4) NOT NULL DEFAULT 0,
    "Accrual" numeric(18,4) NOT NULL DEFAULT 0,
    "PostedJournalId" uuid NULL,
    "Version" integer NOT NULL DEFAULT 1
);

-- Seed default condition types + access sequence for the demo tenant.
INSERT INTO pricing."ConditionTypes"
    ("Id", "TenantId", "Code", "Description", "CalculationType", "Polarity", "ScaleBasis", "AccountKey")
VALUES
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'PR00', 'Base price', 'AMOUNT', 'ADDITIVE', 'VALUE', 'ERL'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'K005', 'Material discount', 'PERCENT', 'SUBTRACTIVE', 'VALUE', 'ERB'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'K007', 'Customer discount', 'PERCENT', 'SUBTRACTIVE', 'VALUE', 'ERB'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'MWST', 'Output tax', 'PERCENT', 'ADDITIVE', 'VALUE', 'MWS'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'RA01', 'Rebate accrual', 'PERCENT', 'SUBTRACTIVE', 'VALUE', 'ERB')
ON CONFLICT ("TenantId", "Code") DO NOTHING;

INSERT INTO pricing."AccessSequences" ("Id", "TenantId", "Code", "Priority", "Active")
VALUES (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'Z001', 10, true)
ON CONFLICT ("TenantId", "Code") DO NOTHING;

DO $$
DECLARE
    v_seq uuid;
    v_tenant uuid := '00000000-0000-0000-0000-000000000001';
BEGIN
    SELECT "Id" INTO v_seq FROM pricing."AccessSequences"
        WHERE "TenantId" = v_tenant AND "Code" = 'Z001' LIMIT 1;
    IF v_seq IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM pricing."AccessSteps" WHERE "TenantId" = v_tenant AND "SequenceId" = v_seq) THEN
        INSERT INTO pricing."AccessSteps"
            ("Id", "TenantId", "SequenceId", "StepNo", "ConditionTypeCode", "FieldSetCsv", "ExclusiveAccess")
        VALUES
            (gen_random_uuid(), v_tenant, v_seq, 10, 'PR00', 'MaterialCode,CustomerCode', false),
            (gen_random_uuid(), v_tenant, v_seq, 20, 'K005', 'MaterialCode', false),
            (gen_random_uuid(), v_tenant, v_seq, 30, 'K007', 'CustomerCode', false),
            (gen_random_uuid(), v_tenant, v_seq, 40, 'MWST', 'MaterialCode', false),
            (gen_random_uuid(), v_tenant, v_seq, 50, 'RA01', 'CustomerCode', false);
    END IF;
END $$;
