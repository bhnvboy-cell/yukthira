-- 076_scim_resources.sql
-- SCIM 2.0 idempotency ledger: persist externalId -> local resource mapping so inbound
-- provisioning create/replace/patch operations are idempotent and deactivation is durable.
-- Rollback (forward corrective only; never drop tenant data automatically):
--   DROP TABLE IF EXISTS identity.scim_resources;

CREATE SCHEMA IF NOT EXISTS identity;

CREATE TABLE IF NOT EXISTS identity.scim_resources (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "ExternalId" varchar(255) NOT NULL,
    "ResourceType" varchar(40) NOT NULL DEFAULT 'User',
    "ScimVersion" varchar(20) NOT NULL DEFAULT '2.0',
    "UserId" uuid NULL,
    "ResourceJson" text NOT NULL DEFAULT '{}',
    "DeletedAtUtc" timestamptz NULL,
    "LastActor" varchar(120) NOT NULL DEFAULT '',
    "LastSource" varchar(40) NOT NULL DEFAULT ''
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_scim_resources_tenant_type_external
    ON identity.scim_resources ("TenantId", "ResourceType", "ExternalId");

CREATE INDEX IF NOT EXISTS ix_scim_resources_tenant_user
    ON identity.scim_resources ("TenantId", "UserId");
