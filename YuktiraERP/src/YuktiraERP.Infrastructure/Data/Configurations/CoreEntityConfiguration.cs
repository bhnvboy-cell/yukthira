using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data.Configurations;

public class AdminUserEntityConfiguration : IEntityTypeConfiguration<AdminUserEntity>
{
    public void Configure(EntityTypeBuilder<AdminUserEntity> builder)
    {
        builder.ToTable("users", "yuktira_core");
    }
}

public class TenantEntityConfiguration : IEntityTypeConfiguration<TenantEntity>
{
    public void Configure(EntityTypeBuilder<TenantEntity> builder)
    {
        builder.ToTable("tenants", "yuktira_core");
    }
}

public class RefreshTokenEntityConfiguration : IEntityTypeConfiguration<RefreshTokenEntity>
{
    public void Configure(EntityTypeBuilder<RefreshTokenEntity> builder)
    {
        builder.ToTable("refresh_tokens", "yuktira_core");
    }
}

public class TenantSettingEntityConfiguration : IEntityTypeConfiguration<TenantSettingEntity>
{
    public void Configure(EntityTypeBuilder<TenantSettingEntity> builder)
    {
        builder.ToTable("tenant_settings", "yuktira_core");
    }
}

public class SystemConfigEntityConfiguration : IEntityTypeConfiguration<SystemConfigEntity>
{
    public void Configure(EntityTypeBuilder<SystemConfigEntity> builder)
    {
        builder.ToTable("system_configs", "yuktira_core");
    }
}

public class ApprovalRequestEntityConfiguration : IEntityTypeConfiguration<ApprovalRequestEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalRequestEntity> builder)
    {
        builder.ToTable("approval_requests", "yuktira_approval");
        builder.Property(e => e.Amount).HasColumnType("decimal(18,2)");
    }
}

public class ApprovalStepEntityConfiguration : IEntityTypeConfiguration<ApprovalStepEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalStepEntity> builder)
    {
        builder.ToTable("approval_steps", "yuktira_approval");
    }
}

public class CustomFieldEntityConfiguration : IEntityTypeConfiguration<CustomFieldEntity>
{
    public void Configure(EntityTypeBuilder<CustomFieldEntity> builder)
    {
        builder.ToTable("custom_fields", "yuktira_customization");
    }
}

public class DocumentLockEntityConfiguration : IEntityTypeConfiguration<DocumentLockEntity>
{
    public void Configure(EntityTypeBuilder<DocumentLockEntity> builder)
    {
        builder.ToTable("document_locks", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.DocumentType, e.DocumentId });
        builder.HasIndex(e => e.ExpiresAt);
    }
}

public class StatusTransitionRuleEntityConfiguration : IEntityTypeConfiguration<StatusTransitionRuleEntity>
{
    public void Configure(EntityTypeBuilder<StatusTransitionRuleEntity> builder)
    {
        builder.ToTable("status_transition_rules", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.ObjectType, e.FromStatus, e.ToStatus }).IsUnique();
    }
}

public class DocumentStatusLogEntityConfiguration : IEntityTypeConfiguration<DocumentStatusLogEntity>
{
    public void Configure(EntityTypeBuilder<DocumentStatusLogEntity> builder)
    {
        builder.ToTable("document_status_logs", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.ObjectType, e.ObjectId });
        builder.HasIndex(e => e.OccurredAtUtc);
    }
}

public class ExceptionWorklistItemEntityConfiguration : IEntityTypeConfiguration<ExceptionWorklistItemEntity>
{
    public void Configure(EntityTypeBuilder<ExceptionWorklistItemEntity> builder)
    {
        builder.ToTable("exception_worklist_items", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.ExceptionKey, e.Status });
        builder.HasIndex(e => new { e.TenantId, e.Status, e.Severity });
    }
}

public class AutomationRuleEntityConfiguration : IEntityTypeConfiguration<AutomationRuleEntity>
{
    public void Configure(EntityTypeBuilder<AutomationRuleEntity> builder)
    {
        builder.ToTable("automation_rules", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.TriggerKey, e.IsActive });
    }
}

public class AutomationLogEntityConfiguration : IEntityTypeConfiguration<AutomationLogEntity>
{
    public void Configure(EntityTypeBuilder<AutomationLogEntity> builder)
    {
        builder.ToTable("automation_logs", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.RuleId, e.ExecutedAtUtc });
        builder.HasIndex(e => new { e.TenantId, e.DocumentType, e.DocumentId });
    }
}

public class ScheduledJobEntityConfiguration : IEntityTypeConfiguration<ScheduledJobEntity>
{
    public void Configure(EntityTypeBuilder<ScheduledJobEntity> builder)
    {
        builder.ToTable("scheduled_jobs", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.IsActive, e.NextDueAtUtc });
    }
}

public class JobRunHistoryEntityConfiguration : IEntityTypeConfiguration<JobRunHistoryEntity>
{
    public void Configure(EntityTypeBuilder<JobRunHistoryEntity> builder)
    {
        builder.ToTable("job_run_history", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.JobId, e.StartedAtUtc });
    }
}

public class ElectronicSignatureEntityConfiguration : IEntityTypeConfiguration<ElectronicSignatureEntity>
{
    public void Configure(EntityTypeBuilder<ElectronicSignatureEntity> builder)
    {
        builder.ToTable("electronic_signatures", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.DocumentType, e.DocumentId });
        builder.HasIndex(e => e.PayloadHash);
    }
}

public class DraftDocumentEntityConfiguration : IEntityTypeConfiguration<DraftDocumentEntity>
{
    public void Configure(EntityTypeBuilder<DraftDocumentEntity> builder)
    {
        builder.ToTable("draft_documents", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.OwnerUserId, e.DocumentType, e.Status });
        builder.HasIndex(e => e.ExpiresAtUtc);
    }
}

public class ValueHelpUsageEntityConfiguration : IEntityTypeConfiguration<ValueHelpUsageEntity>
{
    public void Configure(EntityTypeBuilder<ValueHelpUsageEntity> builder)
    {
        builder.ToTable("value_help_usage", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.UserId, e.Kind, e.Value }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.UserId, e.Kind, e.LastUsedAtUtc });
    }
}

public class DocumentFieldControlEntityConfiguration : IEntityTypeConfiguration<DocumentFieldControlEntity>
{
    public void Configure(EntityTypeBuilder<DocumentFieldControlEntity> builder)
    {
        builder.ToTable("document_field_controls", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.Role, e.DocumentType, e.FieldName }).IsUnique();
    }
}

public class SelectionVariantEntityConfiguration : IEntityTypeConfiguration<SelectionVariantEntity>
{
    public void Configure(EntityTypeBuilder<SelectionVariantEntity> builder)
    {
        builder.ToTable("selection_variants", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.UserId, e.TCode, e.Name }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.Role, e.IsShared });
    }
}

public class MassChangeRunEntityConfiguration : IEntityTypeConfiguration<MassChangeRunEntity>
{
    public void Configure(EntityTypeBuilder<MassChangeRunEntity> builder)
    {
        builder.ToTable("mass_change_runs", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.Status });
    }
}

public class OfflineQueueEntryEntityConfiguration : IEntityTypeConfiguration<OfflineQueueEntryEntity>
{
    public void Configure(EntityTypeBuilder<OfflineQueueEntryEntity> builder)
    {
        builder.ToTable("offline_queue_entries", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.IdempotencyKey }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.DeviceId, e.Status, e.SequenceNumber });
    }
}

public class OutputRuleEntityConfiguration : IEntityTypeConfiguration<OutputRuleEntity>
{
    public void Configure(EntityTypeBuilder<OutputRuleEntity> builder)
    {
        builder.ToTable("output_rules", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.DocumentType, e.IsActive, e.Priority });
    }
}

public class MigrationLoadEntityConfiguration : IEntityTypeConfiguration<MigrationLoadEntity>
{
    public void Configure(EntityTypeBuilder<MigrationLoadEntity> builder)
    {
        builder.ToTable("migration_loads", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.ObjectType, e.Status });
    }
}

public class ApprovalDelegationEntityConfiguration : IEntityTypeConfiguration<ApprovalDelegationEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalDelegationEntity> builder)
    {
        builder.ToTable("approval_delegations", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.DelegatorId, e.IsActive });
        builder.HasIndex(e => new { e.TenantId, e.SubstituteId, e.IsActive });
    }
}

public class FirefighterSessionEntityConfiguration : IEntityTypeConfiguration<FirefighterSessionEntity>
{
    public void Configure(EntityTypeBuilder<FirefighterSessionEntity> builder)
    {
        builder.ToTable("firefighter_sessions", "yuktira_core");
        builder.HasIndex(e => new { e.TenantId, e.UserId, e.Status });
        builder.HasIndex(e => new { e.TenantId, e.ExpiresAtUtc });
    }
}

public class StockMovementEntityConfiguration : IEntityTypeConfiguration<StockMovementEntity>
{
    public void Configure(EntityTypeBuilder<StockMovementEntity> builder)
    {
        builder.ToTable("stock_movements", "yuktira_mm");
        builder.Property(e => e.Quantity).HasColumnType("decimal(18,4)");
        builder.Property(e => e.StockBefore).HasColumnType("decimal(18,4)");
        builder.Property(e => e.StockAfter).HasColumnType("decimal(18,4)");
        builder.Property(e => e.MaterialCode).HasColumnName("material_code");
        builder.Property(e => e.SourceBin).HasColumnName("source_bin");
        builder.Property(e => e.DestinationBin).HasColumnName("destination_bin");
        builder.Property(e => e.UOM).HasColumnName("uom");
        builder.Property(e => e.BatchNumber).HasColumnName("batch_number");
        builder.Property(e => e.PostedBy).HasColumnName("posted_by");
        builder.Property(e => e.MovementDate).HasColumnName("movement_date");
        builder.Property(e => e.MovementNumber).HasColumnName("movement_number");
    }
}

public class MessageDeliveryEntityConfiguration : IEntityTypeConfiguration<MessageDeliveryEntity>
{
    public void Configure(EntityTypeBuilder<MessageDeliveryEntity> builder)
    {
        builder.ToTable("message_deliveries", "yuktira_notification");
    }
}

public class CostAllocationRuleEntityConfiguration : IEntityTypeConfiguration<CostAllocationRuleEntity>
{
    public void Configure(EntityTypeBuilder<CostAllocationRuleEntity> builder)
    {
        builder.ToTable("cost_allocation_rules", "yuktira_fi");
    }
}

public class CostAllocationRunEntityConfiguration : IEntityTypeConfiguration<CostAllocationRunEntity>
{
    public void Configure(EntityTypeBuilder<CostAllocationRunEntity> builder)
    {
        builder.ToTable("cost_allocation_runs", "yuktira_fi");
        builder.Property(e => e.TotalAllocated).HasColumnType("decimal(18,2)");
    }
}

public class CostAllocationDetailEntityConfiguration : IEntityTypeConfiguration<CostAllocationDetailEntity>
{
    public void Configure(EntityTypeBuilder<CostAllocationDetailEntity> builder)
    {
        builder.ToTable("cost_allocation_details", "yuktira_fi");
        builder.Property(e => e.Amount).HasColumnType("decimal(18,2)");
        builder.Property(e => e.SharePercent).HasColumnType("decimal(5,2)");
    }
}

public class LanguageEntityConfiguration : IEntityTypeConfiguration<LanguageEntity>
{
    public void Configure(EntityTypeBuilder<LanguageEntity> builder)
    {
        builder.ToTable("languages", "yuktira_core");
    }
}

public class TranslationEntityConfiguration : IEntityTypeConfiguration<TranslationEntity>
{
    public void Configure(EntityTypeBuilder<TranslationEntity> builder)
    {
        builder.ToTable("translations", "yuktira_core");
    }
}

public class ProjectEntityConfiguration : IEntityTypeConfiguration<ProjectEntity>
{
    public void Configure(EntityTypeBuilder<ProjectEntity> builder)
    {
        builder.ToTable("projects", "yuktira_pp");
        builder.Property(e => e.Budget).HasColumnType("decimal(18,2)");
        builder.Property(e => e.Spent).HasColumnType("decimal(18,2)");
    }
}

public class ProjectTaskEntityConfiguration : IEntityTypeConfiguration<ProjectTaskEntity>
{
    public void Configure(EntityTypeBuilder<ProjectTaskEntity> builder)
    {
        builder.ToTable("project_tasks", "yuktira_pp");
        builder.Property(e => e.PlannedHours).HasColumnType("decimal(18,4)");
        builder.Property(e => e.ActualHours).HasColumnType("decimal(18,4)");
    }
}

public class TimesheetEntryEntityConfiguration : IEntityTypeConfiguration<TimesheetEntryEntity>
{
    public void Configure(EntityTypeBuilder<TimesheetEntryEntity> builder)
    {
        builder.ToTable("timesheet_entries", "yuktira_pp");
        builder.Property(e => e.Hours).HasColumnType("decimal(18,4)");
    }
}

public class EquipmentEntityConfiguration : IEntityTypeConfiguration<EquipmentEntity>
{
    public void Configure(EntityTypeBuilder<EquipmentEntity> builder)
    {
        builder.ToTable("equipment", "yuktira_pm");
    }
}

public class FunctionalLocationEntityConfiguration : IEntityTypeConfiguration<FunctionalLocationEntity>
{
    public void Configure(EntityTypeBuilder<FunctionalLocationEntity> builder)
    {
        builder.ToTable("functional_locations", "yuktira_pm");
        builder.HasIndex(e => e.LocationCode).IsUnique();
    }
}

public class MaintenanceNotificationEntityConfiguration : IEntityTypeConfiguration<MaintenanceNotificationEntity>
{
    public void Configure(EntityTypeBuilder<MaintenanceNotificationEntity> builder)
    {
        builder.ToTable("maintenance_notifications", "yuktira_pm");
        builder.HasIndex(e => e.NotificationNumber).IsUnique();
    }
}

public class MaintenancePlanEntityConfiguration : IEntityTypeConfiguration<MaintenancePlanEntity>
{
    public void Configure(EntityTypeBuilder<MaintenancePlanEntity> builder)
    {
        builder.ToTable("maintenance_plans", "yuktira_pm");
        builder.Property(e => e.EstimatedHours).HasColumnType("decimal(18,4)");
    }
}

public class MaintenanceOrderEntityConfiguration : IEntityTypeConfiguration<MaintenanceOrderEntity>
{
    public void Configure(EntityTypeBuilder<MaintenanceOrderEntity> builder)
    {
        builder.ToTable("maintenance_orders", "yuktira_pm");
        builder.Property(e => e.Cost).HasColumnType("decimal(18,2)");
    }
}

public class SparePartEntityConfiguration : IEntityTypeConfiguration<SparePartEntity>
{
    public void Configure(EntityTypeBuilder<SparePartEntity> builder)
    {
        builder.ToTable("spare_parts", "yuktira_pm");
        builder.Property(e => e.UnitPrice).HasColumnType("decimal(18,4)");
    }
}
