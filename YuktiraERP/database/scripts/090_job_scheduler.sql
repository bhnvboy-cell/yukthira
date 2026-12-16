-- Migration 090: Job scheduler (A7)
-- Recurring/event-driven jobs with run history, retries with backoff, alerts.
-- Columns match the EF model (quoted PascalCase).
-- Schema: yuktira_core

CREATE TABLE IF NOT EXISTS yuktira_core.scheduled_jobs (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "Name" VARCHAR(200) NOT NULL,
    "JobType" VARCHAR(100) NOT NULL DEFAULT '',
    "IntervalSeconds" INT NOT NULL DEFAULT 3600,
    "IsActive" BOOLEAN NOT NULL DEFAULT TRUE,
    "LastRunAtUtc" TIMESTAMP,
    "NextDueAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "LastStatus" VARCHAR(20) NOT NULL DEFAULT '',
    "ConsecutiveFailures" INT NOT NULL DEFAULT 0,
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_scheduled_jobs_tenant_name
    ON yuktira_core.scheduled_jobs("TenantId", "Name");
CREATE INDEX IF NOT EXISTS idx_scheduled_jobs_due
    ON yuktira_core.scheduled_jobs("TenantId", "IsActive", "NextDueAtUtc");

CREATE TABLE IF NOT EXISTS yuktira_core.job_run_history (
    "Id" UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    "TenantId" UUID NOT NULL,
    "JobId" UUID NOT NULL,
    "JobName" VARCHAR(200) NOT NULL DEFAULT '',
    "StartedAtUtc" TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    "FinishedAtUtc" TIMESTAMP,
    "Status" VARCHAR(20) NOT NULL DEFAULT 'Running',
    "ErrorMessage" VARCHAR(1000) NOT NULL DEFAULT '',
    "DurationMs" BIGINT NOT NULL DEFAULT 0,
    "TriggeredBy" VARCHAR(50) NOT NULL DEFAULT 'Scheduler',
    "CreatedAt" TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    "UpdatedAt" TIMESTAMP
);
CREATE INDEX IF NOT EXISTS idx_job_run_history_job
    ON yuktira_core.job_run_history("TenantId", "JobId", "StartedAtUtc");

COMMENT ON TABLE yuktira_core.job_run_history IS
    'Run history per scheduled job (A7): status, error, duration, trigger.';
