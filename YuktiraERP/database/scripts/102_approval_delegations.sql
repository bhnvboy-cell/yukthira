-- Migration 102: Approval delegations & out-of-office substitutes
-- Allows approvers or admins to designate a substitute approver for a date range (globally or per module).
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.approval_delegations (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "DelegatorId" UUID NOT NULL,
    "SubstituteId" UUID NOT NULL,
    "Module" VARCHAR(32) NOT NULL DEFAULT '',
    "ValidFromUtc" TIMESTAMP NOT NULL,
    "ValidToUtc" TIMESTAMP NOT NULL,
    "Reason" VARCHAR(300) NOT NULL DEFAULT '',
    "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
    "CreatedBy" VARCHAR(200) NOT NULL DEFAULT '',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_approval_delegations_delegator
    ON yuktira_core.approval_delegations("TenantId", "DelegatorId", "IsActive");
CREATE INDEX IF NOT EXISTS idx_approval_delegations_substitute
    ON yuktira_core.approval_delegations("TenantId", "SubstituteId", "IsActive");

COMMENT ON TABLE yuktira_core.approval_delegations IS
    'SAP-style approval substitution / out-of-office delegation with validity dates and optional module scope.';
