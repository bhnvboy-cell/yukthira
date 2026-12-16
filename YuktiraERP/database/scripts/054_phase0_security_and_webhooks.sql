-- =============================================================================
-- 054_phase0_security_and_webhooks.sql
-- Adds MustChangePassword to AdminUsers for first-login enforcement in
-- non-Development environments.
-- Rollback: ALTER TABLE IF EXISTS "AdminUsers" DROP COLUMN IF EXISTS "MustChangePassword";
-- =============================================================================

ALTER TABLE IF EXISTS "AdminUsers"
    ADD COLUMN IF NOT EXISTS "MustChangePassword" boolean NOT NULL DEFAULT false;
