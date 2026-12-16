-- Migration 103: Position validity dates & periodic user access reviews (SAP SU01/GRC style)
-- Adds optional ValidFromUtc / ValidToUtc and recertification audit columns to yuktira_sys.user_role_assignments.

ALTER TABLE yuktira_sys.user_role_assignments
    ADD COLUMN IF NOT EXISTS "ValidFromUtc" TIMESTAMP NULL,
    ADD COLUMN IF NOT EXISTS "ValidToUtc" TIMESTAMP NULL,
    ADD COLUMN IF NOT EXISTS "LastReviewedAtUtc" TIMESTAMP NULL,
    ADD COLUMN IF NOT EXISTS "LastReviewedBy" VARCHAR(100) NULL;
