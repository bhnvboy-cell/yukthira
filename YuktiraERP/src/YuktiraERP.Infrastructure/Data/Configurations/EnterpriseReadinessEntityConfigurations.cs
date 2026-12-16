using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data.Configurations;

public static class EnterpriseReadinessEntityConfigurations
{
    public static void ApplyEnterpriseReadinessConfigurations(this ModelBuilder mb)
    {
        // ── pricing schema ─────────────────────────────────────────────────
        mb.Entity<ConditionTypeEntity>(b =>
        {
            b.ToTable("ConditionTypes", "pricing");
            b.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
        });
        mb.Entity<AccessSequenceEntity>(b =>
        {
            b.ToTable("AccessSequences", "pricing");
            b.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
        });
        mb.Entity<AccessStepEntity>(b =>
        {
            b.ToTable("AccessSteps", "pricing");
            b.HasIndex(e => new { e.TenantId, e.SequenceId, e.StepNo });
        });
        mb.Entity<ConditionRecordEntity>(b =>
        {
            b.ToTable("ConditionRecords", "pricing");
            b.HasIndex(e => new { e.TenantId, e.ConditionTypeCode, e.ValidFrom, e.ValidTo });
            b.HasIndex(e => new { e.TenantId, e.MaterialCode, e.CustomerCode });
        });
        mb.Entity<ConditionScaleEntity>(b =>
        {
            b.ToTable("ConditionScales", "pricing");
            b.HasIndex(e => new { e.TenantId, e.RecordId, e.FromQuantity });
        });
        mb.Entity<PriceRequestEntity>(b =>
        {
            b.ToTable("PriceRequests", "pricing");
            b.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
        });
        mb.Entity<PriceTraceEntity>(b =>
        {
            b.ToTable("PriceTraces", "pricing");
            b.HasIndex(e => new { e.TenantId, e.RequestId, e.Step });
        });
        mb.Entity<RebateAccrualEntity>(b => b.ToTable("RebateAccruals", "pricing"));

        // ── costing schema ─────────────────────────────────────────────────
        mb.Entity<CostEstimateEntity>(b =>
        {
            b.ToTable("CostEstimates", "costing");
            b.HasIndex(e => new { e.TenantId, e.MaterialCode, e.Plant, e.CostingVersion });
        });
        mb.Entity<CostComponentEntity>(b =>
        {
            b.ToTable("CostComponents", "costing");
            b.HasIndex(e => new { e.TenantId, e.EstimateId, e.Level });
        });
        mb.Entity<CostActivityRateEntity>(b =>
        {
            b.ToTable("CostActivityRates", "costing");
            b.HasIndex(e => new { e.TenantId, e.Plant, e.CostCenter, e.ActivityType });
        });
        mb.Entity<CostSettlementEntity>(b =>
        {
            b.ToTable("CostSettlements", "costing");
            b.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
        });
        mb.Entity<CostVarianceEntity>(b => b.ToTable("CostVariances", "costing"));
        mb.Entity<WipBalanceEntity>(b =>
        {
            b.ToTable("WipBalances", "costing");
            b.HasIndex(e => new { e.TenantId, e.ProductionOrder, e.Period }).IsUnique();
        });

        // ── people schema ──────────────────────────────────────────────────
        mb.Entity<CountryRuleSetEntity>(b =>
        {
            b.ToTable("CountryRuleSets", "people");
            b.HasIndex(e => new { e.TenantId, e.Country, e.RuleVersion }).IsUnique();
        });
        mb.Entity<PayrollRunEntity>(b =>
        {
            b.ToTable("PayrollRuns", "people");
            b.HasIndex(e => new { e.TenantId, e.InputHash }).IsUnique();
        });
        mb.Entity<PayrollRunLineEntity>(b =>
        {
            b.ToTable("PayrollRunLines", "people");
            b.HasIndex(e => new { e.TenantId, e.RunId, e.EmployeeId });
        });
        mb.Entity<EosbAccrualEntity>(b =>
        {
            b.ToTable("EosbAccruals", "people");
            b.HasIndex(e => new { e.TenantId, e.EmployeeId });
        });
        mb.Entity<WpsBatchEntity>(b => b.ToTable("WpsBatches", "people"));

        // ── tax schema ─────────────────────────────────────────────────────
        mb.Entity<PayrollTaxRuleEntity>(b =>
        {
            b.ToTable("PayrollTaxRules", "tax");
            b.HasIndex(e => new { e.TenantId, e.Country, e.RuleSetVersion, e.LineCode });
        });
        mb.Entity<EInvoiceSubmissionEntity>(b =>
        {
            b.ToTable("EInvoiceSubmissions", "tax");
            b.HasIndex(e => new { e.TenantId, e.InvoiceNumber }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.Status });
        });

        // ── identity schema ────────────────────────────────────────────────
        mb.Entity<PermissionEntity>(b =>
        {
            b.ToTable("Permissions", "identity");
            b.HasIndex(e => new { e.TenantId, e.PermissionKey }).IsUnique();
        });
        mb.Entity<RolePermissionEntity>(b =>
        {
            b.ToTable("RolePermissions", "identity");
            b.HasIndex(e => new { e.TenantId, e.Role, e.PermissionKey }).IsUnique();
        });
        mb.Entity<OrgAssignmentEntity>(b =>
        {
            b.ToTable("OrgAssignments", "identity");
            b.HasIndex(e => new { e.TenantId, e.UserId, e.Dimension, e.Value });
        });
        mb.Entity<PolicyRuleEntity>(b =>
        {
            b.ToTable("PolicyRules", "identity");
            b.HasIndex(e => new { e.TenantId, e.PermissionKey, e.Priority });
        });
        mb.Entity<FieldPolicyEntity>(b =>
        {
            b.ToTable("FieldPolicies", "identity");
            b.HasIndex(e => new { e.TenantId, e.FieldName, e.Purpose });
        });
        mb.Entity<StepUpChallengeEntity>(b =>
        {
            b.ToTable("StepUpChallenges", "identity");
            b.HasIndex(e => new { e.TenantId, e.UserId, e.ChallengeId }).IsUnique();
        });
        mb.Entity<ScimResourceEntity>(b =>
        {
            b.ToTable("scim_resources", "identity");
            b.Property(e => e.ResourceJson).HasColumnType("text");
            b.HasIndex(e => new { e.TenantId, e.ResourceType, e.ExternalId }).IsUnique();
        });
    }
}
