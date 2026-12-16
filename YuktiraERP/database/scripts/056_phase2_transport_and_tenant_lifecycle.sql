-- =============================================================================
-- 056_phase2_transport_and_tenant_lifecycle.sql
-- Phase 2 HA, DR & Operations:
--   1. TransportPackages table for SAP STMS-style signed config transport
--   2. Tenant lifecycle & quota columns on Tenants
--
-- Rollback:
--   DROP TABLE IF EXISTS "TransportPackages";
--   ALTER TABLE IF EXISTS "Tenants" DROP COLUMN IF EXISTS "MaxStorageMb";
--   ALTER TABLE IF EXISTS "Tenants" DROP COLUMN IF EXISTS "MaxApiRequestsPerMinute";
--   ALTER TABLE IF EXISTS "Tenants" DROP COLUMN IF EXISTS "SuspendedAt";
--   ALTER TABLE IF EXISTS "Tenants" DROP COLUMN IF EXISTS "ArchivedAt";
-- =============================================================================

CREATE TABLE IF NOT EXISTS "TransportPackages" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" timestamp with time zone NULL,
    "TenantId" uuid NOT NULL,
    "PackageNumber" text NOT NULL DEFAULT '',
    "Version" text NOT NULL DEFAULT '1.0.0',
    "SourceEnvironment" text NOT NULL DEFAULT 'DEV',
    "TargetEnvironment" text NOT NULL DEFAULT 'QA',
    "PayloadJson" text NOT NULL DEFAULT '{}',
    "Signature" text NOT NULL DEFAULT '',
    "Status" text NOT NULL DEFAULT 'Exported',
    "ApprovedBy" text NOT NULL DEFAULT '',
    "RollbackSnapshotJson" text NOT NULL DEFAULT ''
);

ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "MaxStorageMb" integer NOT NULL DEFAULT 10240;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "MaxApiRequestsPerMinute" integer NOT NULL DEFAULT 1000;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "SuspendedAt" timestamp with time zone NULL;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "ArchivedAt" timestamp with time zone NULL;
