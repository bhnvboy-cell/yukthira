-- Migration 104: Emergency / Firefighter Access (SAP GRC EAM) + Org-Level Position Scoping
-- Creates yuktira_core.firefighter_sessions and adds Plant / CompanyCode / MaxAmount scope columns to user_role_assignments.

CREATE TABLE IF NOT EXISTS yuktira_core.firefighter_sessions (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "UserId" VARCHAR(100) NOT NULL,
    "ElevatedPosition" VARCHAR(64) NOT NULL DEFAULT 'ADMIN',
    "TicketReference" VARCHAR(100) NOT NULL DEFAULT '',
    "Reason" VARCHAR(300) NOT NULL DEFAULT '',
    "GrantedBy" VARCHAR(100) NOT NULL DEFAULT '',
    "StartedAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "ExpiresAtUtc" TIMESTAMP NOT NULL,
    "EndedAtUtc" TIMESTAMP NULL,
    "EndedBy" VARCHAR(100) NULL,
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Active',
    "ActionLogJson" TEXT NOT NULL DEFAULT '[]',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_firefighter_sessions_user
    ON yuktira_core.firefighter_sessions("TenantId", "UserId", "Status");
CREATE INDEX IF NOT EXISTS idx_firefighter_sessions_expires
    ON yuktira_core.firefighter_sessions("TenantId", "ExpiresAtUtc");

ALTER TABLE yuktira_sys.user_role_assignments
    ADD COLUMN IF NOT EXISTS "AllowedPlants" VARCHAR(200) NULL,
    ADD COLUMN IF NOT EXISTS "AllowedCompanyCodes" VARCHAR(200) NULL,
    ADD COLUMN IF NOT EXISTS "MaxAmount" NUMERIC(18,2) NULL;

COMMENT ON TABLE yuktira_core.firefighter_sessions IS
    'Time-boxed emergency/firefighter elevated access sessions with mandatory ticket reference and action audit log.';
