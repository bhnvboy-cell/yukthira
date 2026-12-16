-- 105_iam_grc_and_hcm_sf.sql
-- Multi-Portal Enterprise Suite: SAP GRC / Cloud IAG (iam_grc) & SAP SuccessFactors (hcm_sf)
-- PostgreSQL 18.4 DDL with strict Row-Level Security (SET LOCAL app.tenant_id),
-- effective-dating, optimistic concurrency tokens, and immutable audit trails.

CREATE SCHEMA IF NOT EXISTS iam_grc;
CREATE SCHEMA IF NOT EXISTS hcm_sf;

-- =============================================================================
-- PART A: iam_grc SCHEMA (SAP GRC Access Control / Cloud IAG Equivalent)
-- =============================================================================

CREATE TABLE IF NOT EXISTS iam_grc.access_requests (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    request_number varchar(40) NOT NULL,
    request_type varchar(40) NOT NULL DEFAULT 'AssignRole',
    requester_user_id varchar(128) NOT NULL,
    target_user_id varchar(128) NOT NULL,
    requested_roles_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    requested_tcodes_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    justification text NOT NULL DEFAULT '',
    valid_from_utc timestamptz NULL,
    valid_to_utc timestamptz NULL,
    msmp_path varchar(40) NOT NULL DEFAULT 'PathA_Standard',
    current_stage varchar(64) NOT NULL DEFAULT 'LineManager',
    current_approver_user_id varchar(128) NULL,
    status varchar(40) NOT NULL DEFAULT 'PendingApproval',
    sod_risk_level varchar(20) NOT NULL DEFAULT 'None',
    sod_risk_summary_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    mitigating_control_id varchar(64) NULL,
    qualification_status varchar(48) NOT NULL DEFAULT 'Compliant',
    sla_due_at_utc timestamptz NULL,
    escalation_count int NOT NULL DEFAULT 0,
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_grc_access_requests_tenant_num ON iam_grc.access_requests (tenant_id, request_number);
CREATE INDEX IF NOT EXISTS ix_grc_access_requests_tenant_status ON iam_grc.access_requests (tenant_id, status, current_approver_user_id);

CREATE TABLE IF NOT EXISTS iam_grc.access_request_stages (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    request_id uuid NOT NULL REFERENCES iam_grc.access_requests(id) ON DELETE CASCADE,
    stage_order int NOT NULL,
    stage_name varchar(64) NOT NULL,
    approver_user_id varchar(128) NULL,
    delegated_from_user_id varchar(128) NULL,
    decision varchar(32) NOT NULL DEFAULT 'Pending',
    comments text NOT NULL DEFAULT '',
    mitigating_control_id varchar(64) NULL,
    decided_at_utc timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_grc_stages_request ON iam_grc.access_request_stages (tenant_id, request_id, stage_order);

CREATE TABLE IF NOT EXISTS iam_grc.sod_rules (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    risk_id varchar(40) NOT NULL,
    business_process varchar(64) NOT NULL,
    risk_name varchar(200) NOT NULL,
    severity varchar(20) NOT NULL DEFAULT 'High',
    function_a_code varchar(64) NOT NULL,
    function_a_tcodes_csv text NOT NULL DEFAULT '',
    function_b_code varchar(64) NOT NULL,
    function_b_tcodes_csv text NOT NULL DEFAULT '',
    cross_system_scope varchar(64) NOT NULL DEFAULT 'ERP',
    is_active boolean NOT NULL DEFAULT true,
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_grc_sod_rules_tenant_risk ON iam_grc.sod_rules (tenant_id, risk_id);

CREATE TABLE IF NOT EXISTS iam_grc.mitigating_controls (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    control_code varchar(64) NOT NULL,
    name varchar(200) NOT NULL,
    description text NOT NULL DEFAULT '',
    owner_user_id varchar(128) NOT NULL,
    review_frequency_days int NOT NULL DEFAULT 90,
    is_active boolean NOT NULL DEFAULT true,
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_grc_mitigating_controls_code ON iam_grc.mitigating_controls (tenant_id, control_code);

CREATE TABLE IF NOT EXISTS iam_grc.business_roles (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    role_code varchar(64) NOT NULL,
    name varchar(200) NOT NULL,
    role_type varchar(32) NOT NULL DEFAULT 'Business',
    parent_role_code varchar(64) NULL,
    company_code varchar(32) NULL,
    plant_code varchar(32) NULL,
    included_tcodes_csv text NOT NULL DEFAULT '',
    auto_rule_department varchar(100) NULL,
    auto_rule_position varchar(100) NULL,
    auto_rule_location varchar(100) NULL,
    owner_user_id varchar(128) NOT NULL DEFAULT 'admin',
    is_sensitive boolean NOT NULL DEFAULT false,
    required_course_codes_csv text NOT NULL DEFAULT '',
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_grc_business_roles_code ON iam_grc.business_roles (tenant_id, role_code);

CREATE TABLE IF NOT EXISTS iam_grc.uar_campaigns (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    campaign_code varchar(40) NOT NULL,
    name varchar(200) NOT NULL,
    cycle varchar(32) NOT NULL DEFAULT 'Quarterly',
    due_at_utc timestamptz NOT NULL,
    status varchar(32) NOT NULL DEFAULT 'Open',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_grc_uar_campaigns_code ON iam_grc.uar_campaigns (tenant_id, campaign_code);

CREATE TABLE IF NOT EXISTS iam_grc.uar_review_items (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    campaign_id uuid NOT NULL REFERENCES iam_grc.uar_campaigns(id) ON DELETE CASCADE,
    target_user_id varchar(128) NOT NULL,
    role_code varchar(64) NOT NULL,
    reviewer_user_id varchar(128) NOT NULL,
    decision varchar(24) NOT NULL DEFAULT 'Pending',
    decided_at_utc timestamptz NULL,
    deprovisioned_at_utc timestamptz NULL,
    comments text NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_grc_uar_items_campaign ON iam_grc.uar_review_items (tenant_id, campaign_id, decision);

CREATE TABLE IF NOT EXISTS iam_grc.firefighter_log_reviews (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    firefighter_session_id uuid NOT NULL,
    controller_user_id varchar(128) NOT NULL,
    executed_tcodes_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    table_changes_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    review_status varchar(32) NOT NULL DEFAULT 'PendingReview',
    reviewed_at_utc timestamptz NULL,
    comments text NOT NULL DEFAULT '',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_grc_ff_reviews_session ON iam_grc.firefighter_log_reviews (tenant_id, firefighter_session_id);

CREATE TABLE IF NOT EXISTS iam_grc.audit_logs (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    entity_type varchar(80) NOT NULL,
    entity_id varchar(128) NOT NULL,
    action varchar(64) NOT NULL,
    actor_user_id varchar(128) NOT NULL,
    details_json jsonb NOT NULL DEFAULT '{}'::jsonb,
    occurred_at_utc timestamptz NOT NULL DEFAULT now(),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_grc_audit_logs_tenant_time ON iam_grc.audit_logs (tenant_id, occurred_at_utc DESC);

-- =============================================================================
-- PART B: hcm_sf SCHEMA (SAP SuccessFactors Equivalent)
-- =============================================================================

CREATE TABLE IF NOT EXISTS hcm_sf.employee_profiles (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    employee_number varchar(40) NOT NULL,
    user_id varchar(128) NOT NULL,
    full_name varchar(200) NOT NULL,
    email varchar(200) NOT NULL,
    position_code varchar(64) NOT NULL,
    job_classification varchar(120) NOT NULL DEFAULT '',
    department varchar(100) NOT NULL DEFAULT '',
    org_unit varchar(100) NOT NULL DEFAULT '',
    cost_center varchar(64) NOT NULL DEFAULT '',
    work_location varchar(100) NOT NULL DEFAULT '',
    manager_user_id varchar(128) NULL,
    matrix_manager_user_id varchar(128) NULL,
    employment_status varchar(32) NOT NULL DEFAULT 'Active',
    hire_date_utc timestamptz NOT NULL DEFAULT now(),
    termination_date_utc timestamptz NULL,
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sf_employee_profiles_num ON hcm_sf.employee_profiles (tenant_id, employee_number);
CREATE INDEX IF NOT EXISTS ix_sf_employee_profiles_user ON hcm_sf.employee_profiles (tenant_id, user_id);

CREATE TABLE IF NOT EXISTS hcm_sf.rbp_permissions (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    permission_group_name varchar(120) NOT NULL,
    dynamic_dept_rule varchar(100) NULL,
    dynamic_job_rule varchar(100) NULL,
    dynamic_location_rule varchar(100) NULL,
    permission_role_name varchar(120) NOT NULL,
    target_population varchar(64) NOT NULL DEFAULT 'DirectReports',
    allowed_actions_csv text NOT NULL DEFAULT 'View',
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS hcm_sf.goals (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    owner_user_id varchar(128) NOT NULL,
    parent_goal_id uuid NULL REFERENCES hcm_sf.goals(id) ON DELETE SET NULL,
    cascade_level varchar(32) NOT NULL DEFAULT 'Individual',
    title varchar(250) NOT NULL,
    smart_description text NOT NULL DEFAULT '',
    metric_target varchar(120) NOT NULL DEFAULT '',
    weightage_percent numeric(5,2) NOT NULL DEFAULT 0,
    progress_percent numeric(5,2) NOT NULL DEFAULT 0,
    status varchar(32) NOT NULL DEFAULT 'OnTrack',
    cycle_year int NOT NULL DEFAULT 2026,
    milestones_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_sf_goals_owner_cycle ON hcm_sf.goals (tenant_id, owner_user_id, cycle_year);

CREATE TABLE IF NOT EXISTS hcm_sf.performance_reviews (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    employee_user_id varchar(128) NOT NULL,
    review_cycle varchar(40) NOT NULL DEFAULT '2026-Annual',
    template_name varchar(120) NOT NULL DEFAULT 'Standard 360 Review',
    self_rating numeric(4,2) NOT NULL DEFAULT 0,
    peer_360_avg_rating numeric(4,2) NOT NULL DEFAULT 0,
    manager_rating numeric(4,2) NOT NULL DEFAULT 0,
    goal_score numeric(5,2) NOT NULL DEFAULT 0,
    competency_score numeric(5,2) NOT NULL DEFAULT 0,
    weighted_final_score numeric(5,2) NOT NULL DEFAULT 0,
    potential_rating varchar(20) NOT NULL DEFAULT 'Medium',
    nine_box_cell int NOT NULL DEFAULT 5,
    status varchar(32) NOT NULL DEFAULT 'SelfEvaluation',
    comments text NOT NULL DEFAULT '',
    version int NOT NULL DEFAULT 1,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_sf_reviews_emp_cycle ON hcm_sf.performance_reviews (tenant_id, employee_user_id, review_cycle);

CREATE TABLE IF NOT EXISTS hcm_sf.development_plans (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    employee_user_id varchar(128) NOT NULL,
    target_position_code varchar(64) NOT NULL,
    readiness_score_percent numeric(5,2) NOT NULL DEFAULT 0,
    competency_gaps_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    development_goals_json jsonb NOT NULL DEFAULT '[]'::jsonb,
    mentor_user_id varchar(128) NULL,
    stretch_assignment text NOT NULL DEFAULT '',
    linked_course_codes_csv text NOT NULL DEFAULT '',
    status varchar(32) NOT NULL DEFAULT 'Active',
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS hcm_sf.lms_courses (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    course_code varchar(64) NOT NULL,
    title varchar(200) NOT NULL,
    category varchar(64) NOT NULL DEFAULT 'Compliance',
    mapped_position_codes_csv text NOT NULL DEFAULT '',
    mapped_role_codes_csv text NOT NULL DEFAULT '',
    mapped_tcodes_csv text NOT NULL DEFAULT '',
    gate_mode varchar(32) NOT NULL DEFAULT 'HardBlock',
    validity_days int NOT NULL DEFAULT 365,
    is_mandatory boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sf_lms_courses_code ON hcm_sf.lms_courses (tenant_id, course_code);

CREATE TABLE IF NOT EXISTS hcm_sf.lms_completions (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    user_id varchar(128) NOT NULL,
    course_code varchar(64) NOT NULL,
    completed_at_utc timestamptz NOT NULL DEFAULT now(),
    expires_at_utc timestamptz NULL,
    score_percent numeric(5,2) NOT NULL DEFAULT 100,
    certificate_number varchar(80) NOT NULL DEFAULT '',
    status varchar(32) NOT NULL DEFAULT 'Completed',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_sf_lms_completions_user_course ON hcm_sf.lms_completions (tenant_id, user_id, course_code);

CREATE TABLE IF NOT EXISTS hcm_sf.succession_plans (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    position_code varchar(64) NOT NULL,
    position_title varchar(200) NOT NULL,
    incumbent_user_id varchar(128) NULL,
    criticality varchar(20) NOT NULL DEFAULT 'High',
    flight_risk varchar(20) NOT NULL DEFAULT 'Medium',
    successor_user_id varchar(128) NOT NULL,
    readiness_horizon varchar(32) NOT NULL DEFAULT 'OneToTwoYears',
    talent_pool_name varchar(120) NOT NULL DEFAULT 'Executive Bench',
    effective_from timestamptz NOT NULL DEFAULT now(),
    effective_to timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS hcm_sf.business_rules (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    rule_code varchar(64) NOT NULL,
    entity_name varchar(80) NOT NULL,
    trigger_event varchar(24) NOT NULL DEFAULT 'onSave',
    condition_expression text NOT NULL DEFAULT '',
    action_type varchar(64) NOT NULL,
    action_payload_json jsonb NOT NULL DEFAULT '{}'::jsonb,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sf_business_rules_code ON hcm_sf.business_rules (tenant_id, rule_code);

CREATE TABLE IF NOT EXISTS hcm_sf.audit_logs (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id uuid NOT NULL,
    entity_type varchar(80) NOT NULL,
    entity_id varchar(128) NOT NULL,
    action varchar(64) NOT NULL,
    actor_user_id varchar(128) NOT NULL,
    details_json jsonb NOT NULL DEFAULT '{}'::jsonb,
    occurred_at_utc timestamptz NOT NULL DEFAULT now(),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by varchar(128) NULL,
    updated_by varchar(128) NULL,
    is_deleted boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS ix_sf_audit_logs_tenant_time ON hcm_sf.audit_logs (tenant_id, occurred_at_utc DESC);

-- =============================================================================
-- PART C: STRICT ROW-LEVEL SECURITY ON EVERY TABLE IN iam_grc AND hcm_sf
-- =============================================================================

DO $$
DECLARE
    t record;
    policy_name text;
    tenant_expr text := 'NULLIF(current_setting(''app.tenant_id'', true), '''')';
BEGIN
    FOR t IN
        SELECT pt.schemaname, pt.tablename
        FROM pg_tables pt
        JOIN information_schema.columns c
          ON c.table_schema = pt.schemaname
         AND c.table_name = pt.tablename
         AND c.column_name = 'tenant_id'
        WHERE pt.schemaname IN ('iam_grc', 'hcm_sf')
    LOOP
        policy_name := 'tenant_isolation_' || lower(t.schemaname) || '_' || lower(t.tablename);

        EXECUTE format('ALTER TABLE %I.%I ENABLE ROW LEVEL SECURITY', t.schemaname, t.tablename);
        EXECUTE format('ALTER TABLE %I.%I FORCE ROW LEVEL SECURITY', t.schemaname, t.tablename);

        IF NOT EXISTS (
            SELECT 1 FROM pg_policies
            WHERE schemaname = t.schemaname
              AND tablename = t.tablename
              AND policyname = policy_name
        ) THEN
            EXECUTE format(
                'CREATE POLICY %I ON %I.%I USING (%s IS NOT NULL AND tenant_id = %s::uuid) WITH CHECK (%s IS NOT NULL AND tenant_id = %s::uuid)',
                policy_name, t.schemaname, t.tablename,
                tenant_expr, tenant_expr, tenant_expr, tenant_expr);
        END IF;
    END LOOP;
END $$;
