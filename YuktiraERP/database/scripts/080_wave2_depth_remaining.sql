-- 080_wave2_depth_remaining.sql
-- Wave 2 depth: remaining Phase 4-8 capabilities.
-- Tables are schema-qualified and PascalCase to match EF Core conventions used by
-- Phase 3-8 entities (see 068_pricing_condition_engine.sql).
-- Rollback (reverse dependency order):
--   DROP TABLE IF EXISTS platform."OfflineSyncConflicts";
--   DROP TABLE IF EXISTS platform."MobileDeviceRegistrations";
--   DROP TABLE IF EXISTS platform."ConnectorDeadLetters";
--   DROP TABLE IF EXISTS platform."ConnectorOutboundAttempts";
--   DROP TABLE IF EXISTS platform."CustomSchemaMigrations";
--   DROP TABLE IF EXISTS platform."CustomSchemaVersions";
--   DROP TABLE IF EXISTS hrcrm."ModelLifecycles";
--   DROP TABLE IF EXISTS hrcrm."SemanticQueryBudgets";
--   DROP TABLE IF EXISTS hrcrm."CampaignSendLogs";
--   DROP TABLE IF EXISTS hrcrm."CrmSuppressions";
--   DROP TABLE IF EXISTS hrcrm."CrmConsents";
--   DROP TABLE IF EXISTS hrcrm."TravelRequests";
--   DROP TABLE IF EXISTS hrcrm."TalentReviews";
--   DROP TABLE IF EXISTS hrcrm."Candidates";
--   DROP TABLE IF EXISTS hrcrm."RecruitmentRequisitions";
--   DROP TABLE IF EXISTS mfg."FreightRates";
--   DROP TABLE IF EXISTS mfg."TransportLoads";
--   DROP TABLE IF EXISTS mfg."RecallTraversals";
--   DROP TABLE IF EXISTS mfg."WarehouseTasks";
--   DROP TABLE IF EXISTS mfg."WarehouseHandlingUnits";
--   DROP TABLE IF EXISTS mfg."EngineeringChangeRevisions";
--   DROP TABLE IF EXISTS mfg."VariantSelectionSnapshots";
--   DROP TABLE IF EXISTS commercial."SubcontractComponents";
--   DROP TABLE IF EXISTS commercial."ContractReleases";
--   DROP TABLE IF EXISTS commercial."InventoryOwnerships";
--   DROP TABLE IF EXISTS commercial."CpQQuoteSnapshots";
--   DROP TABLE IF EXISTS commercial."CpQRules";
--   DROP TABLE IF EXISTS commercial."AtpReservations";
--   DROP TABLE IF EXISTS finance."StatutoryArtifacts";
--   DROP TABLE IF EXISTS finance."ImportQuarantines";
--   DROP TABLE IF EXISTS finance."BudgetEncumbrances";
--   DROP TABLE IF EXISTS finance."BudgetLines";
--   DROP TABLE IF EXISTS finance."ComponentDepreciationLines";
--   DROP TABLE IF EXISTS finance."AssetComponents";
--   DROP TABLE IF EXISTS finance."ConsolidationIntercompany";
--   DROP TABLE IF EXISTS finance."ConsolidationRunLines";
--   DROP TABLE IF EXISTS finance."ConsolidationRuns";
--   DROP TABLE IF EXISTS finance."ConsolidationOwnerships";

CREATE SCHEMA IF NOT EXISTS finance;
CREATE SCHEMA IF NOT EXISTS commercial;
CREATE SCHEMA IF NOT EXISTS mfg;
CREATE SCHEMA IF NOT EXISTS hrcrm;
CREATE SCHEMA IF NOT EXISTS platform;

-- ────────────────────────────── finance ──────────────────────────────
CREATE TABLE IF NOT EXISTS finance."ConsolidationOwnerships" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "GroupCode" varchar(40) NOT NULL DEFAULT 'GRP1',
    "ParentEntityCode" varchar(40) NOT NULL DEFAULT '',
    "SubsidiaryCode" varchar(40) NOT NULL DEFAULT '',
    "OwnershipPercent" numeric(9,4) NOT NULL DEFAULT 100,
    "Method" varchar(20) NOT NULL DEFAULT 'FULL',
    "FunctionalCurrency" varchar(10) NOT NULL DEFAULT 'USD',
    "GroupCurrency" varchar(10) NOT NULL DEFAULT 'USD',
    "AcquisitionCost" numeric(18,4) NOT NULL DEFAULT 0,
    "NetAssetsAtAcquisition" numeric(18,4) NOT NULL DEFAULT 0,
    "GoodwillAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "MinorityInterestAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "IsActive" boolean NOT NULL DEFAULT TRUE,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_consolidation_ownerships ON finance."ConsolidationOwnerships" ("TenantId", "SubsidiaryCode");

CREATE TABLE IF NOT EXISTS finance."ConsolidationRuns" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "GroupCode" varchar(40) NOT NULL DEFAULT '',
    "FiscalPeriod" varchar(10) NOT NULL DEFAULT '',
    "GroupCurrency" varchar(10) NOT NULL DEFAULT 'USD',
    "Status" varchar(30) NOT NULL DEFAULT 'Completed',
    "TotalTranslatedRevenue" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalTranslatedCost" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalCta" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalMinorityInterest" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalGoodwill" numeric(18,4) NOT NULL DEFAULT 0,
    "TotalEliminations" numeric(18,4) NOT NULL DEFAULT 0,
    "RunBy" varchar(100) NOT NULL DEFAULT 'system',
    "RunAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_consolidation_runs ON finance."ConsolidationRuns" ("TenantId", "GroupCode", "FiscalPeriod");

CREATE TABLE IF NOT EXISTS finance."ConsolidationRunLines" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "EntityCode" varchar(40) NOT NULL DEFAULT '',
    "FunctionalCurrency" varchar(10) NOT NULL DEFAULT '',
    "OwnershipPercent" numeric(9,4) NOT NULL DEFAULT 100,
    "LocalRevenue" numeric(18,4) NOT NULL DEFAULT 0,
    "LocalCost" numeric(18,4) NOT NULL DEFAULT 0,
    "TranslatedRevenue" numeric(18,4) NOT NULL DEFAULT 0,
    "TranslatedCost" numeric(18,4) NOT NULL DEFAULT 0,
    "CtaAdjustment" numeric(18,4) NOT NULL DEFAULT 0,
    "MinorityInterest" numeric(18,4) NOT NULL DEFAULT 0,
    "EliminationAmount" numeric(18,4) NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_consolidation_run_lines ON finance."ConsolidationRunLines" ("TenantId", "RunId");

CREATE TABLE IF NOT EXISTS finance."ConsolidationIntercompany" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "GroupCode" varchar(40) NOT NULL DEFAULT '',
    "FiscalPeriod" varchar(10) NOT NULL DEFAULT '',
    "FromEntityCode" varchar(40) NOT NULL DEFAULT '',
    "ToEntityCode" varchar(40) NOT NULL DEFAULT '',
    "AccountCode" varchar(40) NOT NULL DEFAULT '',
    "Amount" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(10) NOT NULL DEFAULT 'USD',
    "GroupAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "DocumentNumber" varchar(60) NOT NULL DEFAULT '',
    "IsEliminated" boolean NOT NULL DEFAULT FALSE,
    "EliminationDocumentNumber" varchar(60) NULL
);
CREATE INDEX IF NOT EXISTS ix_consolidation_intercompany ON finance."ConsolidationIntercompany" ("TenantId", "GroupCode", "FiscalPeriod");

CREATE TABLE IF NOT EXISTS finance."AssetComponents" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "AssetCode" varchar(60) NOT NULL DEFAULT '',
    "ComponentCode" varchar(60) NOT NULL DEFAULT '',
    "Description" varchar(150) NOT NULL DEFAULT '',
    "AcquisitionCost" numeric(18,4) NOT NULL DEFAULT 0,
    "UsefulLifeMonths" integer NOT NULL DEFAULT 60,
    "ResidualValue" numeric(18,4) NOT NULL DEFAULT 0,
    "AccumulatedDepreciation" numeric(18,4) NOT NULL DEFAULT 0,
    "AccumulatedImpairment" numeric(18,4) NOT NULL DEFAULT 0,
    "DepreciationMethod" varchar(30) NOT NULL DEFAULT 'STRAIGHT_LINE',
    "Status" varchar(30) NOT NULL DEFAULT 'Active',
    "InServiceDate" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_asset_components ON finance."AssetComponents" ("TenantId", "AssetCode", "ComponentCode");

CREATE TABLE IF NOT EXISTS finance."ComponentDepreciationLines" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ComponentId" uuid NOT NULL,
    "AssetCode" varchar(60) NOT NULL DEFAULT '',
    "ComponentCode" varchar(60) NOT NULL DEFAULT '',
    "DepreciationArea" varchar(30) NOT NULL DEFAULT '01_IFRS',
    "FiscalPeriod" varchar(10) NOT NULL DEFAULT '',
    "Amount" numeric(18,4) NOT NULL DEFAULT 0,
    "AccumulatedDepreciation" numeric(18,4) NOT NULL DEFAULT 0,
    "CarryingValue" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Posted',
    "HasImpairment" boolean NOT NULL DEFAULT FALSE,
    "ImpairmentAmount" numeric(18,4) NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_component_depreciation_lines ON finance."ComponentDepreciationLines" ("TenantId", "ComponentId", "FiscalPeriod");

CREATE TABLE IF NOT EXISTS finance."BudgetLines" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "BudgetVersion" varchar(30) NOT NULL DEFAULT 'V1',
    "FiscalYear" varchar(10) NOT NULL DEFAULT '2026',
    "CostCenter" varchar(40) NOT NULL DEFAULT '',
    "AccountCode" varchar(40) NOT NULL DEFAULT '',
    "BudgetAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "ActualAmount" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(10) NOT NULL DEFAULT 'USD',
    "Status" varchar(30) NOT NULL DEFAULT 'Approved'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_budget_lines ON finance."BudgetLines" ("TenantId", "BudgetVersion", "FiscalYear", "CostCenter", "AccountCode");
CREATE INDEX IF NOT EXISTS ix_budget_lines_lookup ON finance."BudgetLines" ("TenantId", "FiscalYear", "CostCenter", "AccountCode");

CREATE TABLE IF NOT EXISTS finance."BudgetEncumbrances" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "BudgetLineId" uuid NOT NULL,
    "DocumentNumber" varchar(60) NOT NULL DEFAULT '',
    "Amount" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Reserved',
    "ReservedBy" varchar(100) NOT NULL DEFAULT '',
    "ExpiresAtUtc" timestamptz NOT NULL DEFAULT NOW(),
    "ReleasedAtUtc" timestamptz NULL,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_budget_encumbrances ON finance."BudgetEncumbrances" ("TenantId", "BudgetLineId", "Status");

CREATE TABLE IF NOT EXISTS finance."ImportQuarantines" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ImportType" varchar(40) NOT NULL DEFAULT 'BANK_STATEMENT',
    "SourceFormat" varchar(20) NOT NULL DEFAULT '',
    "SourceReference" varchar(100) NOT NULL DEFAULT '',
    "ErrorCode" varchar(60) NOT NULL DEFAULT '',
    "ErrorMessage" varchar(500) NOT NULL DEFAULT '',
    "RawContent" text NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'Quarantined',
    "LineHint" integer NOT NULL DEFAULT 0,
    "ReprocessedAtUtc" timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_import_quarantines ON finance."ImportQuarantines" ("TenantId", "Status");

CREATE TABLE IF NOT EXISTS finance."StatutoryArtifacts" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ArtifactType" varchar(30) NOT NULL DEFAULT 'XBRL',
    "Regime" varchar(40) NOT NULL DEFAULT '',
    "FiscalPeriod" varchar(10) NOT NULL DEFAULT '',
    "ContentType" varchar(60) NOT NULL DEFAULT 'application/xml',
    "Content" text NOT NULL DEFAULT '',
    "ContentHash" varchar(80) NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'Generated',
    "GeneratedAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_statutory_artifacts ON finance."StatutoryArtifacts" ("TenantId", "FiscalPeriod", "ArtifactType");

-- Extend existing finance tables for Wave 2 depth.
ALTER TABLE IF EXISTS public.bank_statement_imports ADD COLUMN IF NOT EXISTS status varchar(30) NOT NULL DEFAULT 'Processed';
ALTER TABLE IF EXISTS public.bank_statement_imports ADD COLUMN IF NOT EXISTS error_summary varchar(1000) NOT NULL DEFAULT '';

-- ──────────────────────────── commercial ────────────────────────────
CREATE TABLE IF NOT EXISTS commercial."AtpReservations" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ReservationNumber" varchar(60) NOT NULL DEFAULT '',
    "MaterialCode" varchar(60) NOT NULL DEFAULT '',
    "CustomerGroup" varchar(60) NOT NULL DEFAULT '*',
    "Period" varchar(10) NOT NULL DEFAULT '',
    "Quantity" numeric(18,4) NOT NULL DEFAULT 0,
    "ConfirmedQuantity" numeric(18,4) NOT NULL DEFAULT 0,
    "BackorderQuantity" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Reserved',
    "ExpiresAtUtc" timestamptz NOT NULL,
    "CreatedBy" varchar(100) NOT NULL DEFAULT '',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_atp_reservations ON commercial."AtpReservations" ("TenantId", "ReservationNumber");
CREATE INDEX IF NOT EXISTS ix_atp_reservations_lookup ON commercial."AtpReservations" ("TenantId", "MaterialCode", "Status");

CREATE TABLE IF NOT EXISTS commercial."CpQRules" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ProductCode" varchar(60) NOT NULL DEFAULT '',
    "RuleCode" varchar(60) NOT NULL DEFAULT '',
    "RuleType" varchar(20) NOT NULL DEFAULT 'REQUIRES',
    "Characteristic" varchar(60) NOT NULL DEFAULT '',
    "ConstraintJson" text NOT NULL DEFAULT '{}',
    "PriceAdjustment" numeric(18,4) NOT NULL DEFAULT 0,
    "RuleVersion" integer NOT NULL DEFAULT 1,
    "IsActive" boolean NOT NULL DEFAULT TRUE
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_cpq_rules ON commercial."CpQRules" ("TenantId", "ProductCode", "RuleCode");

CREATE TABLE IF NOT EXISTS commercial."CpQQuoteSnapshots" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "QuoteNumber" varchar(60) NOT NULL DEFAULT '',
    "ProductCode" varchar(60) NOT NULL DEFAULT '',
    "ConfigurationJson" text NOT NULL DEFAULT '{}',
    "PricedTotal" numeric(18,4) NOT NULL DEFAULT 0,
    "RuleVersion" integer NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Snapshotted',
    "CreatedBy" varchar(100) NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_cpq_quote_snapshots ON commercial."CpQQuoteSnapshots" ("TenantId", "QuoteNumber");

CREATE TABLE IF NOT EXISTS commercial."InventoryOwnerships" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "DocumentNumber" varchar(60) NOT NULL DEFAULT '',
    "MaterialCode" varchar(60) NOT NULL DEFAULT '',
    "BatchNumber" varchar(60) NOT NULL DEFAULT '',
    "Quantity" numeric(18,4) NOT NULL DEFAULT 0,
    "OwnerType" varchar(20) NOT NULL DEFAULT 'COMPANY',
    "OwnerCode" varchar(60) NOT NULL DEFAULT '',
    "LocationCode" varchar(60) NOT NULL DEFAULT '',
    "OwnershipType" varchar(30) NOT NULL DEFAULT 'STANDARD',
    "Status" varchar(30) NOT NULL DEFAULT 'Active',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_inventory_ownerships ON commercial."InventoryOwnerships" ("TenantId", "MaterialCode", "Status");

CREATE TABLE IF NOT EXISTS commercial."ContractReleases" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ContractId" uuid NOT NULL,
    "ReleaseNumber" varchar(60) NOT NULL DEFAULT '',
    "AmountOrQty" numeric(18,4) NOT NULL DEFAULT 0,
    "ReleasedBy" varchar(100) NOT NULL DEFAULT '',
    "ReleasedAtUtc" timestamptz NOT NULL DEFAULT NOW(),
    "Status" varchar(30) NOT NULL DEFAULT 'Released'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_contract_releases ON commercial."ContractReleases" ("TenantId", "ContractId", "ReleaseNumber");

CREATE TABLE IF NOT EXISTS commercial."SubcontractComponents" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ParentMaterialCode" varchar(60) NOT NULL DEFAULT '',
    "ComponentMaterialCode" varchar(60) NOT NULL DEFAULT '',
    "BatchNumber" varchar(60) NOT NULL DEFAULT '',
    "SupplierCode" varchar(60) NOT NULL DEFAULT '',
    "WorkOrderNumber" varchar(60) NOT NULL DEFAULT '',
    "QuantityConsumed" numeric(18,4) NOT NULL DEFAULT 0,
    "QuantityReceived" numeric(18,4) NOT NULL DEFAULT 0,
    "GenealogyJson" text NOT NULL DEFAULT '[]',
    "Status" varchar(30) NOT NULL DEFAULT 'Consumed'
);
CREATE INDEX IF NOT EXISTS ix_subcontract_components ON commercial."SubcontractComponents" ("TenantId", "ParentMaterialCode", "WorkOrderNumber");

-- Extend existing procurement tables for contract ceilings and RFx SoD.
ALTER TABLE IF EXISTS public.procurement_contracts ADD COLUMN IF NOT EXISTS valid_to timestamptz NULL;
ALTER TABLE IF EXISTS public.procurement_contracts ADD COLUMN IF NOT EXISTS created_by varchar(100) NOT NULL DEFAULT '';
ALTER TABLE IF EXISTS public.procurement_rfx ADD COLUMN IF NOT EXISTS created_by varchar(100) NOT NULL DEFAULT '';

-- ─────────────────────────── mfg / logistics ───────────────────────────
CREATE TABLE IF NOT EXISTS mfg."VariantSelectionSnapshots" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ClassCode" varchar(60) NOT NULL DEFAULT '',
    "ProductCode" varchar(60) NOT NULL DEFAULT '',
    "ConfigurationJson" text NOT NULL DEFAULT '{}',
    "ResolvedPrice" numeric(18,4) NOT NULL DEFAULT 0,
    "IsSatisfiable" boolean NOT NULL DEFAULT TRUE,
    "ResolutionNotes" varchar(500) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_variant_selection_snapshots ON mfg."VariantSelectionSnapshots" ("TenantId", "ClassCode", "ProductCode");

CREATE TABLE IF NOT EXISTS mfg."EngineeringChangeRevisions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ChangeNumber" varchar(60) NOT NULL DEFAULT '',
    "Revision" varchar(20) NOT NULL DEFAULT 'A',
    "TargetMaterialCode" varchar(60) NOT NULL DEFAULT '',
    "BomVersion" varchar(40) NOT NULL DEFAULT 'V1',
    "RoutingVersion" varchar(40) NOT NULL DEFAULT 'R1',
    "EffectivityFrom" timestamptz NOT NULL,
    "EffectivityTo" timestamptz NULL,
    "SupersededBy" varchar(60) NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'Draft',
    "CreatedBy" varchar(100) NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_engineering_change_revisions ON mfg."EngineeringChangeRevisions" ("TenantId", "TargetMaterialCode", "Revision");
CREATE INDEX IF NOT EXISTS ix_engineering_change_revisions_eff ON mfg."EngineeringChangeRevisions" ("TenantId", "TargetMaterialCode", "EffectivityFrom");

CREATE TABLE IF NOT EXISTS mfg."WarehouseHandlingUnits" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "HuNumber" varchar(60) NOT NULL DEFAULT '',
    "ParentHuId" uuid NULL,
    "MaterialCode" varchar(60) NOT NULL DEFAULT '',
    "BatchNumber" varchar(60) NOT NULL DEFAULT '',
    "Quantity" numeric(18,4) NOT NULL DEFAULT 0,
    "LocationCode" varchar(60) NOT NULL DEFAULT '',
    "HuType" varchar(20) NOT NULL DEFAULT 'LPN',
    "Status" varchar(30) NOT NULL DEFAULT 'Active'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_warehouse_handling_units ON mfg."WarehouseHandlingUnits" ("TenantId", "HuNumber");
CREATE INDEX IF NOT EXISTS ix_warehouse_handling_units_parent ON mfg."WarehouseHandlingUnits" ("TenantId", "ParentHuId");

CREATE TABLE IF NOT EXISTS mfg."WarehouseTasks" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "TaskNumber" varchar(60) NOT NULL DEFAULT '',
    "TaskType" varchar(30) NOT NULL DEFAULT 'CROSS_DOCK',
    "SourceHuNumber" varchar(60) NOT NULL DEFAULT '',
    "TargetHuNumber" varchar(60) NOT NULL DEFAULT '',
    "MaterialCode" varchar(60) NOT NULL DEFAULT '',
    "Quantity" numeric(18,4) NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Open',
    "AssignedTo" varchar(100) NOT NULL DEFAULT '',
    "CompletedAtUtc" timestamptz NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_warehouse_tasks ON mfg."WarehouseTasks" ("TenantId", "TaskNumber");

CREATE TABLE IF NOT EXISTS mfg."RecallTraversals" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RecallNumber" varchar(60) NOT NULL DEFAULT '',
    "SourceBatchNumber" varchar(60) NOT NULL DEFAULT '',
    "AffectedBatchesJson" text NOT NULL DEFAULT '[]',
    "AffectedLocationsJson" text NOT NULL DEFAULT '[]',
    "Depth" integer NOT NULL DEFAULT 0,
    "Status" varchar(30) NOT NULL DEFAULT 'Computed'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_recall_traversals ON mfg."RecallTraversals" ("TenantId", "RecallNumber");

CREATE TABLE IF NOT EXISTS mfg."TransportLoads" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "LoadNumber" varchar(60) NOT NULL DEFAULT '',
    "CarrierCode" varchar(60) NOT NULL DEFAULT '',
    "Mode" varchar(20) NOT NULL DEFAULT 'ROAD',
    "Origin" varchar(100) NOT NULL DEFAULT '',
    "Destination" varchar(100) NOT NULL DEFAULT '',
    "WeightKg" numeric(18,4) NOT NULL DEFAULT 0,
    "VolumeM3" numeric(18,4) NOT NULL DEFAULT 0,
    "FreightRate" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(10) NOT NULL DEFAULT 'USD',
    "TenderStatus" varchar(30) NOT NULL DEFAULT 'Draft',
    "IsDangerousGoods" boolean NOT NULL DEFAULT FALSE,
    "DangerousGoodsClass" varchar(40) NOT NULL DEFAULT '',
    "IsQuarantined" boolean NOT NULL DEFAULT FALSE,
    "QuarantineReason" varchar(300) NOT NULL DEFAULT '',
    "TrackingStatus" varchar(40) NOT NULL DEFAULT 'Planned'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_transport_loads ON mfg."TransportLoads" ("TenantId", "LoadNumber");

CREATE TABLE IF NOT EXISTS mfg."FreightRates" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "CarrierCode" varchar(60) NOT NULL DEFAULT '',
    "Origin" varchar(100) NOT NULL DEFAULT '',
    "Destination" varchar(100) NOT NULL DEFAULT '',
    "Mode" varchar(20) NOT NULL DEFAULT 'ROAD',
    "BaseRate" numeric(18,4) NOT NULL DEFAULT 0,
    "PerKgRate" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(10) NOT NULL DEFAULT 'USD',
    "ValidFrom" timestamptz NOT NULL,
    "ValidTo" timestamptz NOT NULL,
    "Status" varchar(30) NOT NULL DEFAULT 'Active'
);
CREATE INDEX IF NOT EXISTS ix_freight_rates ON mfg."FreightRates" ("TenantId", "CarrierCode", "Origin", "Destination", "Mode");

-- ─────────────────────────── hrcrm / analytics ───────────────────────────
CREATE TABLE IF NOT EXISTS hrcrm."RecruitmentRequisitions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RequisitionNumber" varchar(60) NOT NULL DEFAULT '',
    "Title" varchar(150) NOT NULL DEFAULT '',
    "Department" varchar(80) NOT NULL DEFAULT '',
    "Openings" integer NOT NULL DEFAULT 1,
    "Status" varchar(30) NOT NULL DEFAULT 'Open',
    "HiringManager" varchar(100) NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_recruitment_requisitions ON hrcrm."RecruitmentRequisitions" ("TenantId", "RequisitionNumber");

CREATE TABLE IF NOT EXISTS hrcrm."Candidates" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "RequisitionId" uuid NOT NULL,
    "FullName" varchar(150) NOT NULL DEFAULT '',
    "Email" varchar(150) NOT NULL DEFAULT '',
    "Stage" varchar(30) NOT NULL DEFAULT 'Applied',
    "ConsentGranted" boolean NOT NULL DEFAULT FALSE,
    "Score" numeric(9,4) NOT NULL DEFAULT 0,
    "AppliedAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_candidates_email ON hrcrm."Candidates" ("TenantId", "RequisitionId", "Email");

CREATE TABLE IF NOT EXISTS hrcrm."TalentReviews" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "EmployeeCode" varchar(60) NOT NULL DEFAULT '',
    "ReviewPeriod" varchar(20) NOT NULL DEFAULT '',
    "PerformanceBand" varchar(20) NOT NULL DEFAULT 'Meets',
    "PotentialBand" varchar(20) NOT NULL DEFAULT 'Medium',
    "SuccessorForRole" varchar(100) NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'Draft'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_talent_reviews ON hrcrm."TalentReviews" ("TenantId", "EmployeeCode", "ReviewPeriod");

CREATE TABLE IF NOT EXISTS hrcrm."TravelRequests" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "EmployeeCode" varchar(60) NOT NULL DEFAULT '',
    "Purpose" varchar(200) NOT NULL DEFAULT '',
    "EstimatedCost" numeric(18,4) NOT NULL DEFAULT 0,
    "Currency" varchar(10) NOT NULL DEFAULT 'USD',
    "DepartureDate" timestamptz NOT NULL,
    "ReturnDate" timestamptz NOT NULL,
    "Status" varchar(30) NOT NULL DEFAULT 'Submitted',
    "ApprovedBy" varchar(100) NOT NULL DEFAULT '',
    "ApprovedAtUtc" timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_travel_requests ON hrcrm."TravelRequests" ("TenantId", "EmployeeCode", "Status");

CREATE TABLE IF NOT EXISTS hrcrm."CrmConsents" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "SubjectKey" varchar(150) NOT NULL DEFAULT '',
    "Channel" varchar(20) NOT NULL DEFAULT 'EMAIL',
    "Purpose" varchar(40) NOT NULL DEFAULT 'MARKETING',
    "Granted" boolean NOT NULL DEFAULT FALSE,
    "ConsentVersion" varchar(20) NOT NULL DEFAULT '1.0',
    "UpdatedAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_crm_consents ON hrcrm."CrmConsents" ("TenantId", "SubjectKey", "Channel", "Purpose");

CREATE TABLE IF NOT EXISTS hrcrm."CrmSuppressions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "SubjectKey" varchar(150) NOT NULL DEFAULT '',
    "Channel" varchar(20) NOT NULL DEFAULT '*',
    "Reason" varchar(200) NOT NULL DEFAULT '',
    "ExpiresAtUtc" timestamptz NULL,
    "Status" varchar(30) NOT NULL DEFAULT 'Active'
);
CREATE INDEX IF NOT EXISTS ix_crm_suppressions ON hrcrm."CrmSuppressions" ("TenantId", "SubjectKey", "Channel", "Status");

CREATE TABLE IF NOT EXISTS hrcrm."CampaignSendLogs" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "JourneyId" uuid NOT NULL,
    "SubjectKey" varchar(150) NOT NULL DEFAULT '',
    "Channel" varchar(20) NOT NULL DEFAULT 'EMAIL',
    "Result" varchar(30) NOT NULL DEFAULT 'Sent',
    "Reason" varchar(200) NOT NULL DEFAULT '',
    "SentAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_campaign_send_logs ON hrcrm."CampaignSendLogs" ("TenantId", "JourneyId", "SubjectKey", "Channel");

CREATE TABLE IF NOT EXISTS hrcrm."SemanticQueryBudgets" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "MetricCode" varchar(60) NOT NULL DEFAULT '',
    "WindowMinutes" integer NOT NULL DEFAULT 1,
    "MaxExecutionsPerWindow" integer NOT NULL DEFAULT 60,
    "UsedInWindow" integer NOT NULL DEFAULT 0,
    "WindowStartUtc" timestamptz NOT NULL DEFAULT NOW(),
    "MaxRows" integer NOT NULL DEFAULT 5000
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_semantic_query_budgets ON hrcrm."SemanticQueryBudgets" ("TenantId", "MetricCode");

CREATE TABLE IF NOT EXISTS hrcrm."ModelLifecycles" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ModelId" uuid NOT NULL,
    "ModelName" varchar(80) NOT NULL DEFAULT '',
    "IsChampion" boolean NOT NULL DEFAULT FALSE,
    "DriftScore" numeric(9,4) NOT NULL DEFAULT 0,
    "DriftThreshold" numeric(9,4) NOT NULL DEFAULT 0.25,
    "QualityScore" numeric(9,4) NOT NULL DEFAULT 1,
    "QualityThreshold" numeric(9,4) NOT NULL DEFAULT 0.6,
    "Status" varchar(30) NOT NULL DEFAULT 'Candidate',
    "EvaluatedAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_model_lifecycles ON hrcrm."ModelLifecycles" ("TenantId", "ModelName", "Status");

-- Extend existing expense claims for replay/duplicate control and approvals.
ALTER TABLE IF EXISTS public.expense_claims ADD COLUMN IF NOT EXISTS receipt_hash varchar(80) NOT NULL DEFAULT '';
ALTER TABLE IF EXISTS public.expense_claims ADD COLUMN IF NOT EXISTS replay_key varchar(100) NOT NULL DEFAULT '';
ALTER TABLE IF EXISTS public.expense_claims ADD COLUMN IF NOT EXISTS approved_by varchar(100) NOT NULL DEFAULT '';
ALTER TABLE IF EXISTS public.expense_claims ADD COLUMN IF NOT EXISTS approved_at_utc timestamptz NULL;
CREATE INDEX IF NOT EXISTS ix_expense_claims_replay ON public.expense_claims (tenant_id, replay_key);

-- ────────────────────────────── platform ──────────────────────────────
CREATE TABLE IF NOT EXISTS platform."CustomSchemaVersions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "TargetEntity" varchar(80) NOT NULL DEFAULT '',
    "Version" integer NOT NULL DEFAULT 1,
    "SchemaJson" text NOT NULL DEFAULT '{}',
    "Status" varchar(30) NOT NULL DEFAULT 'Published',
    "PublishedBy" varchar(100) NOT NULL DEFAULT '',
    "PublishedAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_custom_schema_versions ON platform."CustomSchemaVersions" ("TenantId", "TargetEntity", "Version");

CREATE TABLE IF NOT EXISTS platform."CustomSchemaMigrations" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "TargetEntity" varchar(80) NOT NULL DEFAULT '',
    "FromVersion" integer NOT NULL DEFAULT 0,
    "ToVersion" integer NOT NULL DEFAULT 0,
    "Description" varchar(200) NOT NULL DEFAULT '',
    "TransformJson" text NOT NULL DEFAULT '{}',
    "Status" varchar(30) NOT NULL DEFAULT 'Pending',
    "AppliedAtUtc" timestamptz NULL,
    "RowsAffected" integer NOT NULL DEFAULT 0
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_custom_schema_migrations ON platform."CustomSchemaMigrations" ("TenantId", "TargetEntity", "FromVersion", "ToVersion");

CREATE TABLE IF NOT EXISTS platform."ConnectorOutboundAttempts" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ConnectorCode" varchar(60) NOT NULL DEFAULT '',
    "Destination" varchar(500) NOT NULL DEFAULT '',
    "ResolvedIp" varchar(60) NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'Pending',
    "AttemptCount" integer NOT NULL DEFAULT 0,
    "ErrorCode" varchar(60) NOT NULL DEFAULT '',
    "ErrorMessage" varchar(300) NOT NULL DEFAULT '',
    "NextRetryAtUtc" timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_connector_outbound_attempts ON platform."ConnectorOutboundAttempts" ("TenantId", "ConnectorCode", "CreatedAt");

CREATE TABLE IF NOT EXISTS platform."ConnectorDeadLetters" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ConnectorCode" varchar(60) NOT NULL DEFAULT '',
    "Destination" varchar(500) NOT NULL DEFAULT '',
    "Payload" text NOT NULL DEFAULT '',
    "ErrorMessage" varchar(300) NOT NULL DEFAULT '',
    "Status" varchar(30) NOT NULL DEFAULT 'DeadLettered',
    "ReplayCount" integer NOT NULL DEFAULT 0,
    "ReplayedAtUtc" timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_connector_dead_letters ON platform."ConnectorDeadLetters" ("TenantId", "ConnectorCode", "Status");

CREATE TABLE IF NOT EXISTS platform."MobileDeviceRegistrations" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "DeviceId" varchar(100) NOT NULL DEFAULT '',
    "UserId" varchar(100) NOT NULL DEFAULT '',
    "Platform" varchar(20) NOT NULL DEFAULT 'ANDROID',
    "PushToken" varchar(300) NOT NULL DEFAULT '',
    "PushOptOut" boolean NOT NULL DEFAULT FALSE,
    "LastSeenAtUtc" timestamptz NOT NULL DEFAULT NOW()
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_mobile_device_registrations ON platform."MobileDeviceRegistrations" ("TenantId", "DeviceId");

CREATE TABLE IF NOT EXISTS platform."OfflineSyncConflicts" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "DeviceId" varchar(100) NOT NULL DEFAULT '',
    "EntityType" varchar(80) NOT NULL DEFAULT '',
    "RecordId" uuid NOT NULL,
    "ClientVersion" integer NOT NULL DEFAULT 0,
    "ServerVersion" integer NOT NULL DEFAULT 0,
    "ClientPayloadJson" text NOT NULL DEFAULT '{}',
    "ServerPayloadJson" text NOT NULL DEFAULT '{}',
    "ResolutionStrategy" varchar(30) NOT NULL DEFAULT 'ServerWins',
    "Status" varchar(30) NOT NULL DEFAULT 'Open',
    "ResolvedBy" varchar(100) NOT NULL DEFAULT '',
    "ResolvedAtUtc" timestamptz NULL
);
CREATE INDEX IF NOT EXISTS ix_offline_sync_conflicts ON platform."OfflineSyncConflicts" ("TenantId", "DeviceId", "Status");
CREATE INDEX IF NOT EXISTS ix_offline_sync_conflicts_record ON platform."OfflineSyncConflicts" ("TenantId", "EntityType", "RecordId");
