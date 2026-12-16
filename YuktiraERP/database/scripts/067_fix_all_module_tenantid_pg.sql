-- 067_fix_all_module_tenantid_pg.sql
-- Ensures all tables across every yuktira_* module schema have "TenantId" and high-contention tables have "Version".

DO $$
DECLARE
    rec RECORD;
BEGIN
    FOR rec IN
        SELECT table_schema, table_name
        FROM information_schema.tables
        WHERE table_schema LIKE 'yuktira\_%' ESCAPE '\'
          AND table_type = 'BASE TABLE'
    LOOP
        EXECUTE format(
            'ALTER TABLE %I.%I ADD COLUMN IF NOT EXISTS "TenantId" uuid NOT NULL DEFAULT ''00000000-0000-0000-0000-000000000001'';',
            rec.table_schema, rec.table_name
        );
    END LOOP;
END $$;

ALTER TABLE IF EXISTS yuktira_mm.purchase_orders ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;
ALTER TABLE IF EXISTS yuktira_sd.sales_orders ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;
ALTER TABLE IF EXISTS yuktira_wm.stock_balances ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;
ALTER TABLE IF EXISTS yuktira_fi.accounts ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;
