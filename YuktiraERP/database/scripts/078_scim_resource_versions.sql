-- 078_scim_resource_versions.sql
-- Add optimistic-concurrency versions to the SCIM idempotency ledger and allow ledger rows
-- without an externalId (SCIM-managed users created without one) while keeping externalId
-- unique per (tenant, resourceType) via the existing unique index (NULLs are distinct in PG).
-- Rollback (forward corrective only; never drop tenant data automatically):
--   ALTER TABLE IF EXISTS identity.scim_resources DROP COLUMN IF EXISTS "Version";

ALTER TABLE IF EXISTS identity.scim_resources
    ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 1;

ALTER TABLE IF EXISTS identity.scim_resources
    ALTER COLUMN "ExternalId" DROP NOT NULL;
