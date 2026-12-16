-- 064_fix_admin_users_pg.sql
-- Ensures yuktira_core.admin_users has MustChangePassword for non-Development password rotation.
ALTER TABLE IF EXISTS yuktira_core.admin_users ADD COLUMN IF NOT EXISTS "MustChangePassword" boolean NOT NULL DEFAULT false;
