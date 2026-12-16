-- ============================================================
-- Migration 081: QM Depth (QA32 / QE51N / QA11 + cross-module)
-- Adds inspection lot origin/source columns, characteristic-based
-- results recording, usage-decision stock split, audit trail,
-- vendor quality rating, PM calibration guard and PP quality hold.
-- ============================================================

-- Tracked and executed transactionally by SqlMigrationRunner.

-- ── yuktira_qm.inspection_lots ─────────────────────────────────────────────
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "MaterialId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "OriginCode" VARCHAR(5) DEFAULT '01';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "SourceModule" VARCHAR(10) DEFAULT 'MM';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "SourceReferenceId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "SourceReferenceNumber" VARCHAR(50) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "VendorOrCustomerId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "LotQty" DECIMAL(18,4) DEFAULT 0;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "StartDate" TIMESTAMP;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "EndDate" TIMESTAMP;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "InspectionPlanId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "SystemStatus" VARCHAR(10) DEFAULT 'REL';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_lots" ADD COLUMN IF NOT EXISTS "TrafficLight" VARCHAR(10) DEFAULT 'YELLOW';

CREATE INDEX IF NOT EXISTS "IX_qm_lots_tenant_origin_traffic"
    ON "yuktira_qm"."inspection_lots" ("TenantId", "OriginCode", "TrafficLight");
CREATE INDEX IF NOT EXISTS "IX_qm_lots_tenant_material_batch"
    ON "yuktira_qm"."inspection_lots" ("TenantId", "MaterialCode", "BatchNumber");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_qm_lots_tenant_lot_number"
    ON "yuktira_qm"."inspection_lots" ("TenantId", "LotNumber");

-- ── yuktira_qm.inspection_results ──────────────────────────────────────────
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "LotId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "PlanCharId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "NumericValue" DECIMAL(18,6);
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "QualitativeValue" TEXT;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "Valuation" VARCHAR(20) DEFAULT 'PENDING';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "DefectCode" VARCHAR(50) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "EquipmentIdUsed" VARCHAR(50) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "InspectorUserId" VARCHAR(100) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_results" ADD COLUMN IF NOT EXISTS "RecordedAt" TIMESTAMP;

CREATE INDEX IF NOT EXISTS "IX_qm_results_tenant_lot_char"
    ON "yuktira_qm"."inspection_results" ("TenantId", "LotId", "PlanCharId");

-- ── yuktira_qm.usage_decisions ─────────────────────────────────────────────
ALTER TABLE IF EXISTS "yuktira_qm"."usage_decisions" ADD COLUMN IF NOT EXISTS "LotId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."usage_decisions" ADD COLUMN IF NOT EXISTS "SampleQty" DECIMAL(18,4) DEFAULT 0;
ALTER TABLE IF EXISTS "yuktira_qm"."usage_decisions" ADD COLUMN IF NOT EXISTS "SledBbdDate" TIMESTAMP;
ALTER TABLE IF EXISTS "yuktira_qm"."usage_decisions" ADD COLUMN IF NOT EXISTS "DecidedByUserId" VARCHAR(100) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."usage_decisions" ADD COLUMN IF NOT EXISTS "DecidedAt" TIMESTAMP;

CREATE INDEX IF NOT EXISTS "IX_qm_ud_lot" ON "yuktira_qm"."usage_decisions" ("LotId");

-- ── yuktira_qm.quality_notifications ───────────────────────────────────────
ALTER TABLE IF EXISTS "yuktira_qm"."quality_notifications" ADD COLUMN IF NOT EXISTS "LotId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."quality_notifications" ADD COLUMN IF NOT EXISTS "DefectCategory" VARCHAR(20) DEFAULT 'VENDOR';
ALTER TABLE IF EXISTS "yuktira_qm"."quality_notifications" ADD COLUMN IF NOT EXISTS "ReferenceEntityId" UUID;
ALTER TABLE IF EXISTS "yuktira_qm"."quality_notifications" ADD COLUMN IF NOT EXISTS "CorrectiveAction" TEXT DEFAULT '';

-- ── yuktira_qm.inspection_plan_characteristics (MIC assignment depth) ──────
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "CharType" VARCHAR(30) DEFAULT 'QUANTITATIVE';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "Uom" VARCHAR(20) DEFAULT '';
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "LowerSpec" DECIMAL(18,6);
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "UpperSpec" DECIMAL(18,6);
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "TargetValue" DECIMAL(18,6);
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "RequiredEquipmentId" VARCHAR(50);
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "IsMandatory" BOOLEAN DEFAULT TRUE;
ALTER TABLE IF EXISTS "yuktira_qm"."inspection_plan_characteristics" ADD COLUMN IF NOT EXISTS "AllowedValuesJson" TEXT;

-- ── yuktira_pm.equipment (ALCOA+ calibration guard) ────────────────────────
ALTER TABLE IF EXISTS "yuktira_pm"."equipment" ADD COLUMN IF NOT EXISTS "CalibrationStatus" VARCHAR(30) DEFAULT 'UNKNOWN';
ALTER TABLE IF EXISTS "yuktira_pm"."equipment" ADD COLUMN IF NOT EXISTS "LastCalibratedAt" TIMESTAMP;
ALTER TABLE IF EXISTS "yuktira_pm"."equipment" ADD COLUMN IF NOT EXISTS "NextCalibrationDue" TIMESTAMP;

CREATE INDEX IF NOT EXISTS "IX_pm_equipment_calibration"
    ON "yuktira_pm"."equipment" ("CalibrationStatus", "NextCalibrationDue");

-- ── yuktira_pp.production_orders (quality hold) ────────────────────────────
ALTER TABLE IF EXISTS "yuktira_pp"."production_orders" ADD COLUMN IF NOT EXISTS "QualityHold" BOOLEAN DEFAULT FALSE;
ALTER TABLE IF EXISTS "yuktira_pp"."production_orders" ADD COLUMN IF NOT EXISTS "QualityHoldReason" VARCHAR(500);

-- ── yuktira_qm.audit_logs ──────────────────────────────────────────────────
CREATE TABLE IF NOT EXISTS "yuktira_qm"."audit_logs" (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "EntityType" VARCHAR(50) NOT NULL DEFAULT '',
    "EntityId" UUID NOT NULL,
    "Action" VARCHAR(50) NOT NULL DEFAULT '',
    "UserId" VARCHAR(100) NOT NULL DEFAULT '',
    "DetailsJson" JSONB NOT NULL DEFAULT '{}'::jsonb,
    "OccurredAtUtc" TIMESTAMP NOT NULL DEFAULT NOW(),
    "CreatedAt" TIMESTAMP NOT NULL DEFAULT NOW(),
    "UpdatedAt" TIMESTAMP
);

CREATE INDEX IF NOT EXISTS "IX_qm_audit_logs_tenant_entity"
    ON "yuktira_qm"."audit_logs" ("TenantId", "EntityType", "EntityId");
CREATE INDEX IF NOT EXISTS "IX_qm_audit_logs_occurred"
    ON "yuktira_qm"."audit_logs" ("OccurredAtUtc");

-- ── yuktira_qm.vendor_ratings ──────────────────────────────────────────────
CREATE TABLE IF NOT EXISTS "yuktira_qm"."vendor_ratings" (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "VendorId" UUID NOT NULL,
    "Rating" DECIMAL(5,2) NOT NULL DEFAULT 100,
    "Inspections" INT NOT NULL DEFAULT 0,
    "Rejections" INT NOT NULL DEFAULT 0,
    "LastUpdatedAtUtc" TIMESTAMP NOT NULL DEFAULT NOW(),
    "CreatedAt" TIMESTAMP NOT NULL DEFAULT NOW(),
    "UpdatedAt" TIMESTAMP
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_qm_vendor_ratings_tenant_vendor"
    ON "yuktira_qm"."vendor_ratings" ("TenantId", "VendorId");
