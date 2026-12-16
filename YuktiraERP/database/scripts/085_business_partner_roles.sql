-- Migration 085: Business partner roles (H5)
-- One business_partner master with roles. Columns match the EF model
-- (quoted PascalCase). Defensive: skips cleanly when the EF-owned base table
-- does not exist on this database (older script-built databases).
-- Schema: masterdata

DO $$
BEGIN
    IF to_regclass('masterdata.business_partners') IS NULL THEN
        RAISE NOTICE '085_business_partner_roles skipped: masterdata.business_partners does not exist';
        RETURN;
    END IF;

    EXECUTE 'ALTER TABLE masterdata.business_partners ADD COLUMN IF NOT EXISTS "TenantId" UUID NOT NULL DEFAULT ''00000000-0000-0000-0000-000000000001''';
    EXECUTE 'DROP INDEX IF EXISTS masterdata."IX_business_partners_Code"';
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS uq_business_partners_tenant_code ON masterdata.business_partners("TenantId", "Code")';

    EXECUTE $ddl$
        CREATE TABLE IF NOT EXISTS masterdata.business_partner_roles (
            "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
            "TenantId" UUID NOT NULL,
            "BusinessPartnerId" UUID NOT NULL REFERENCES masterdata.business_partners("Id") ON DELETE CASCADE,
            "Role" INT NOT NULL,
            "LegacySource" VARCHAR(200),
            "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
            "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
            "UpdatedAt" TIMESTAMP
        )
    $ddl$;
    EXECUTE 'CREATE UNIQUE INDEX IF NOT EXISTS uq_bp_roles_tenant_partner_role ON masterdata.business_partner_roles("TenantId", "BusinessPartnerId", "Role")';
    EXECUTE 'CREATE INDEX IF NOT EXISTS idx_bp_roles_partner ON masterdata.business_partner_roles("BusinessPartnerId")';
    EXECUTE 'COMMENT ON TABLE masterdata.business_partner_roles IS ''Roles per business partner (H5): customer, vendor, employee, lead, contact. Legacy masters remain readable.''';
END $$;
