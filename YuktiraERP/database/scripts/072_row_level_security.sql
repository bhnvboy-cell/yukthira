-- 072_row_level_security.sql
-- Wave 1E: Tenant row-level security for Wave 1 schemas. Policies are permissive only when
-- no tenant context is set, so existing background jobs keep working. When the app sets
-- app.tenant_id (transaction-local via set_tenant_context), reads/writes are restricted.
-- Rollback:
--   SELECT public.clear_tenant_context();
--   (drop each policy named tenant_isolation_<table>)
--   DROP FUNCTION IF EXISTS public.set_tenant_context(uuid);
--   DROP FUNCTION IF EXISTS public.clear_tenant_context();

CREATE OR REPLACE FUNCTION public.set_tenant_context(p_tenant uuid)
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    PERFORM set_config('app.tenant_id', COALESCE(p_tenant::text, ''), true);
END;
$$;

CREATE OR REPLACE FUNCTION public.clear_tenant_context()
RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    PERFORM set_config('app.tenant_id', '', false);
END;
$$;

DO $$
DECLARE
    t record;
    policy_name text;
    tenant_expr text := 'NULLIF(current_setting(''app.tenant_id'', true), '''')';
BEGIN
    FOR t IN
        SELECT pt.schemaname, pt.tablename
        FROM pg_tables pt
        JOIN information_schema.columns c
          ON c.table_schema = pt.schemaname
         AND c.table_name = pt.tablename
         AND c.column_name = 'TenantId'
        WHERE pt.schemaname IN ('pricing', 'costing', 'people', 'tax', 'identity')
    LOOP
        policy_name := 'tenant_isolation_' || lower(t.tablename);

        EXECUTE format('ALTER TABLE %I.%I ENABLE ROW LEVEL SECURITY', t.schemaname, t.tablename);
        EXECUTE format('ALTER TABLE %I.%I FORCE ROW LEVEL SECURITY', t.schemaname, t.tablename);

        IF NOT EXISTS (
            SELECT 1 FROM pg_policies
            WHERE schemaname = t.schemaname
              AND tablename = t.tablename
              AND policyname = policy_name
        ) THEN
            EXECUTE format(
                'CREATE POLICY %I ON %I.%I USING (%s IS NULL OR "TenantId" = %s::uuid) WITH CHECK (%s IS NULL OR "TenantId" = %s::uuid)',
                policy_name, t.schemaname, t.tablename,
                tenant_expr, tenant_expr, tenant_expr, tenant_expr);
        END IF;
    END LOOP;
END $$;
