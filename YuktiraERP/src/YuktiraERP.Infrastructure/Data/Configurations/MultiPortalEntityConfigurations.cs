using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data.Configurations;

public static class MultiPortalModelBuilderExtensions
{
    public static void ConfigureMultiPortalEntities(this ModelBuilder modelBuilder)
    {
        // iam_grc schema
        modelBuilder.Entity<GrcAccessRequestEntity>(e =>
        {
            e.ToTable("access_requests", "iam_grc");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.RequestNumber }).IsUnique();
        });
        modelBuilder.Entity<GrcAccessRequestStageEntity>(e =>
        {
            e.ToTable("access_request_stages", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.RequestId, x.StageOrder });
        });
        modelBuilder.Entity<GrcSodRuleEntity>(e =>
        {
            e.ToTable("sod_rules", "iam_grc");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.RiskId }).IsUnique();
        });
        modelBuilder.Entity<GrcMitigatingControlEntity>(e =>
        {
            e.ToTable("mitigating_controls", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.ControlCode }).IsUnique();
        });
        modelBuilder.Entity<GrcBusinessRoleEntity>(e =>
        {
            e.ToTable("business_roles", "iam_grc");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.RoleCode }).IsUnique();
        });
        modelBuilder.Entity<GrcUarCampaignEntity>(e =>
        {
            e.ToTable("uar_campaigns", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CampaignCode }).IsUnique();
        });
        modelBuilder.Entity<GrcUarReviewItemEntity>(e =>
        {
            e.ToTable("uar_review_items", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CampaignId, x.Decision });
        });
        modelBuilder.Entity<GrcFirefighterLogReviewEntity>(e =>
        {
            e.ToTable("firefighter_log_reviews", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.FirefighterSessionId });
        });
        modelBuilder.Entity<GrcAuditLogEntity>(e =>
        {
            e.ToTable("audit_logs", "iam_grc");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.OccurredAtUtc });
        });

        // hcm_sf schema
        modelBuilder.Entity<SfEmployeeProfileEntity>(e =>
        {
            e.ToTable("employee_profiles", "hcm_sf");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.EmployeeNumber }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.UserId });
        });
        modelBuilder.Entity<SfRbpRuleEntity>(e =>
        {
            e.ToTable("rbp_permissions", "hcm_sf");
            e.HasKey(x => x.Id);
        });
        modelBuilder.Entity<SfGoalEntity>(e =>
        {
            e.ToTable("goals", "hcm_sf");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.OwnerUserId, x.CycleYear });
        });
        modelBuilder.Entity<SfPerformanceReviewEntity>(e =>
        {
            e.ToTable("performance_reviews", "hcm_sf");
            e.HasKey(x => x.Id);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TenantId, x.EmployeeUserId, x.ReviewCycle });
        });
        modelBuilder.Entity<SfDevelopmentPlanEntity>(e =>
        {
            e.ToTable("development_plans", "hcm_sf");
            e.HasKey(x => x.Id);
        });
        modelBuilder.Entity<SfLmsCourseEntity>(e =>
        {
            e.ToTable("lms_courses", "hcm_sf");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.CourseCode }).IsUnique();
        });
        modelBuilder.Entity<SfLmsCompletionEntity>(e =>
        {
            e.ToTable("lms_completions", "hcm_sf");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.UserId, x.CourseCode });
        });
        modelBuilder.Entity<SfSuccessionPlanEntity>(e =>
        {
            e.ToTable("succession_plans", "hcm_sf");
            e.HasKey(x => x.Id);
        });
        modelBuilder.Entity<SfBusinessRuleEntity>(e =>
        {
            e.ToTable("business_rules", "hcm_sf");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.RuleCode }).IsUnique();
        });
        modelBuilder.Entity<SfAuditLogEntity>(e =>
        {
            e.ToTable("audit_logs", "hcm_sf");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.TenantId, x.OccurredAtUtc });
        });
    }
}
