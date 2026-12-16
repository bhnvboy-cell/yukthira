-- 071_normalized_identity_policy.sql
-- Wave 1C: Normalized identity policy — permission catalog, role grants, org assignments,
-- deny-by-default policy rules, field-level masking and step-up challenges.
-- Rollback:
--   DROP TABLE IF EXISTS identity."StepUpChallenges";
--   DROP TABLE IF EXISTS identity."FieldPolicies";
--   DROP TABLE IF EXISTS identity."PolicyRules";
--   DROP TABLE IF EXISTS identity."OrgAssignments";
--   DROP TABLE IF EXISTS identity."RolePermissions";
--   DROP TABLE IF EXISTS identity."Permissions";
--   DROP SCHEMA IF EXISTS identity;

CREATE SCHEMA IF NOT EXISTS identity;

CREATE TABLE IF NOT EXISTS identity."Permissions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "PermissionKey" varchar(120) NOT NULL DEFAULT '',
    "Description" varchar(120) NOT NULL DEFAULT '',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_permissions_tenant_key
    ON identity."Permissions" ("TenantId", "PermissionKey");

CREATE TABLE IF NOT EXISTS identity."RolePermissions" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "Role" varchar(80) NOT NULL DEFAULT '',
    "PermissionKey" varchar(120) NOT NULL DEFAULT '',
    "Effect" varchar(10) NOT NULL DEFAULT 'ALLOW',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_role_permissions_tenant_role_key
    ON identity."RolePermissions" ("TenantId", "Role", "PermissionKey");

CREATE TABLE IF NOT EXISTS identity."OrgAssignments" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "Dimension" varchar(20) NOT NULL DEFAULT 'company',
    "Value" varchar(60) NOT NULL DEFAULT '',
    "IncludeDescendants" boolean NOT NULL DEFAULT true,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_org_assignments_tenant_user
    ON identity."OrgAssignments" ("TenantId", "UserId", "Dimension", "Value");

CREATE TABLE IF NOT EXISTS identity."PolicyRules" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "PermissionKey" varchar(120) NOT NULL DEFAULT '',
    "Effect" varchar(10) NOT NULL DEFAULT 'Deny',
    "Priority" integer NOT NULL DEFAULT 100,
    "ConditionJson" text NOT NULL DEFAULT '{}',
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_policy_rules_tenant_key_priority
    ON identity."PolicyRules" ("TenantId", "PermissionKey", "Priority");

CREATE TABLE IF NOT EXISTS identity."FieldPolicies" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "FieldName" varchar(120) NOT NULL DEFAULT '',
    "Purpose" varchar(40) NOT NULL DEFAULT '*',
    "Effect" varchar(10) NOT NULL DEFAULT 'MASK',
    "Role" varchar(80) NULL,
    "Version" integer NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_field_policies_tenant_field
    ON identity."FieldPolicies" ("TenantId", "FieldName", "Purpose");

CREATE TABLE IF NOT EXISTS identity."StepUpChallenges" (
    "Id" uuid PRIMARY KEY,
    "CreatedAt" timestamptz NOT NULL DEFAULT NOW(),
    "UpdatedAt" timestamptz NULL,
    "TenantId" uuid NOT NULL,
    "UserId" uuid NOT NULL,
    "ChallengeId" varchar(80) NOT NULL DEFAULT '',
    "Nonce" varchar(80) NOT NULL DEFAULT '',
    "Action" varchar(120) NOT NULL DEFAULT '',
    "Audience" varchar(120) NOT NULL DEFAULT '',
    "ExpiresAtUtc" timestamptz NOT NULL DEFAULT NOW(),
    "ConsumedAtUtc" timestamptz NULL,
    "Status" varchar(20) NOT NULL DEFAULT 'Pending'
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_step_up_challenges_tenant_user_challenge
    ON identity."StepUpChallenges" ("TenantId", "UserId", "ChallengeId");

-- Seed permission catalog and baseline role grants for the demo tenant.
INSERT INTO identity."Permissions" ("Id", "TenantId", "PermissionKey", "Description")
VALUES
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'pricing.simulate', 'Simulate pricing conditions'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'pricing.conditions.write', 'Maintain condition records'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'costing.rollup', 'Run product cost roll-up'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'costing.settle', 'Settle production orders'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'payroll.run', 'Run country payroll'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'payroll.rules.write', 'Maintain payroll rule sets'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'identity.admin', 'Administer identity policy')
ON CONFLICT ("TenantId", "PermissionKey") DO NOTHING;

INSERT INTO identity."RolePermissions" ("Id", "TenantId", "Role", "PermissionKey", "Effect")
VALUES
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'pricing.simulate', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'pricing.conditions.write', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'costing.rollup', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'costing.settle', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'payroll.run', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'payroll.rules.write', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'SUPER_ADMIN', 'identity.admin', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'ADMIN', 'pricing.simulate', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'ADMIN', 'costing.rollup', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'ADMIN', 'payroll.run', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'POWER_USER', 'pricing.simulate', 'ALLOW'),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'POWER_USER', 'costing.rollup', 'ALLOW')
ON CONFLICT ("TenantId", "Role", "PermissionKey") DO NOTHING;

INSERT INTO identity."FieldPolicies" ("Id", "TenantId", "FieldName", "Purpose", "Effect", "Role")
VALUES
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'nationalId', '*', 'MASK', NULL),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'bankAccount', '*', 'MASK', NULL),
    (gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'salary', 'analytics', 'OMIT', NULL)
ON CONFLICT DO NOTHING;
