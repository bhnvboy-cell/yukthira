-- Migration 088: Automation core (A6/A8)
-- Configurable auto-action rules + application log with full trace.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.automation_rules (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "Name" VARCHAR(200) NOT NULL,
    "TriggerType" VARCHAR(20) NOT NULL DEFAULT 'Event',
    "TriggerKey" VARCHAR(200) NOT NULL,
    "ConditionJson" TEXT NOT NULL DEFAULT '{}',
    "ActionType" VARCHAR(100) NOT NULL,
    "ActionConfigJson" TEXT NOT NULL DEFAULT '{}',
    "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
    "DryRunOnly" BOOLEAN NOT NULL DEFAULT FALSE,
    "Priority" INT NOT NULL DEFAULT 100,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_automation_rules_trigger
    ON yuktira_core.automation_rules("TenantId", "TriggerKey", "IsActive");

CREATE TABLE IF NOT EXISTS yuktira_core.automation_logs (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "RuleId" UUID NOT NULL,
    "RuleName" VARCHAR(200) NOT NULL DEFAULT '',
    "TriggerKey" VARCHAR(200) NOT NULL DEFAULT '',
    "InputJson" TEXT NOT NULL DEFAULT '{}',
    "ResultJson" TEXT NOT NULL DEFAULT '{}',
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Success',
    "ErrorMessage" VARCHAR(1000) NOT NULL DEFAULT '',
    "DocumentType" VARCHAR(64) NOT NULL DEFAULT '',
    "DocumentId" VARCHAR(100) NOT NULL DEFAULT '',
    "ExecutedAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "DurationMs" BIGINT NOT NULL DEFAULT 0,
    "Actor" VARCHAR(200) NOT NULL DEFAULT 'SYSTEM',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_automation_logs_rule
    ON yuktira_core.automation_logs("TenantId", "RuleId", "ExecutedAtUtc");
CREATE INDEX IF NOT EXISTS idx_automation_logs_document
    ON yuktira_core.automation_logs("TenantId", "DocumentType", "DocumentId");

COMMENT ON TABLE yuktira_core.automation_logs IS
    'Application log for every automatic action (A8): trigger, rule, inputs, result, errors, duration.';
