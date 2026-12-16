-- 063_fix_tenants_pg.sql
-- Ensures yuktira_core.tenants has Phase 2 lifecycle & quota columns even if 056 ran earlier.
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "MaxStorageMb" integer NOT NULL DEFAULT 10240;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "MaxApiRequestsPerMinute" integer NOT NULL DEFAULT 1000;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "SuspendedAt" timestamp with time zone NULL;
ALTER TABLE IF EXISTS yuktira_core.tenants ADD COLUMN IF NOT EXISTS "ArchivedAt" timestamp with time zone NULL;
