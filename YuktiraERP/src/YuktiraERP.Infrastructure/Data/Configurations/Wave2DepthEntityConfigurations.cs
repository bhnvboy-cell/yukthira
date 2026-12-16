using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data.Configurations;

public static class Wave2DepthEntityConfigurations
{
    public static void ApplyWave2DepthConfigurations(this ModelBuilder mb)
    {
        // ── finance (Phase 4) ──────────────────────────────────────────────
        mb.Entity<ConsolidationOwnershipEntity>(b =>
        {
            b.ToTable("ConsolidationOwnerships", "finance");
            b.HasIndex(e => new { e.TenantId, e.ParentEntityCode, e.SubsidiaryCode }).IsUnique();
            b.Property(e => e.OwnershipPercent).HasPrecision(9, 4);
        });
        mb.Entity<ConsolidationRunEntity>(b =>
        {
            b.ToTable("ConsolidationRuns", "finance");
            b.HasIndex(e => new { e.TenantId, e.GroupCode, e.FiscalPeriod }).IsUnique();
            b.Property(e => e.GroupCurrency).HasMaxLength(10);
        });
        mb.Entity<ConsolidationRunLineEntity>(b =>
        {
            b.ToTable("ConsolidationRunLines", "finance");
            b.HasIndex(e => new { e.TenantId, e.RunId, e.EntityCode });
            b.Property(e => e.TranslatedRevenue).HasPrecision(18, 4);
        });
        mb.Entity<ConsolidationIntercompanyEntity>(b =>
        {
            b.ToTable("ConsolidationIntercompany", "finance");
            b.HasIndex(e => new { e.TenantId, e.GroupCode, e.FiscalPeriod, e.FromEntityCode, e.ToEntityCode });
            b.Property(e => e.Amount).HasPrecision(18, 4);
        });
        mb.Entity<AssetComponentEntity>(b =>
        {
            b.ToTable("AssetComponents", "finance");
            b.HasIndex(e => new { e.TenantId, e.AssetCode, e.ComponentCode }).IsUnique();
            b.Property(e => e.AcquisitionCost).HasPrecision(18, 4);
        });
        mb.Entity<ComponentDepreciationLineEntity>(b =>
        {
            b.ToTable("ComponentDepreciationLines", "finance");
            b.HasIndex(e => new { e.TenantId, e.ComponentId, e.FiscalPeriod });
            b.Property(e => e.Amount).HasPrecision(18, 4);
        });
        mb.Entity<BudgetLineEntity>(b =>
        {
            b.ToTable("BudgetLines", "finance");
            b.HasIndex(e => new { e.TenantId, e.BudgetVersion, e.FiscalYear, e.CostCenter, e.AccountCode }).IsUnique();
            b.Property(e => e.BudgetAmount).HasPrecision(18, 4);
        });
        mb.Entity<BudgetEncumbranceEntity>(b =>
        {
            b.ToTable("BudgetEncumbrances", "finance");
            b.HasIndex(e => new { e.TenantId, e.BudgetLineId, e.Status });
            b.Property(e => e.Amount).HasPrecision(18, 4);
        });
        mb.Entity<ImportQuarantineEntity>(b =>
        {
            b.ToTable("ImportQuarantines", "finance");
            b.HasIndex(e => new { e.TenantId, e.ImportType, e.Status });
        });
        mb.Entity<StatutoryArtifactEntity>(b =>
        {
            b.ToTable("StatutoryArtifacts", "finance");
            b.HasIndex(e => new { e.TenantId, e.FiscalPeriod, e.ArtifactType });
        });

        // ── commercial (Phase 5) ───────────────────────────────────────────
        mb.Entity<AtpReservationEntity>(b =>
        {
            b.ToTable("AtpReservations", "commercial");
            b.HasIndex(e => new { e.TenantId, e.MaterialCode, e.Status });
            b.HasIndex(e => new { e.TenantId, e.ReservationNumber }).IsUnique();
            b.Property(e => e.Quantity).HasPrecision(18, 4);
            b.Property(e => e.ConfirmedQuantity).HasPrecision(18, 4);
            b.Property(e => e.BackorderQuantity).HasPrecision(18, 4);
        });
        mb.Entity<CpQRuleEntity>(b =>
        {
            b.ToTable("CpQRules", "commercial");
            b.HasIndex(e => new { e.TenantId, e.ProductCode, e.RuleCode }).IsUnique();
            b.Property(e => e.PriceAdjustment).HasPrecision(18, 4);
        });
        mb.Entity<CpQQuoteSnapshotEntity>(b =>
        {
            b.ToTable("CpQQuoteSnapshots", "commercial");
            b.HasIndex(e => new { e.TenantId, e.QuoteNumber }).IsUnique();
            b.Property(e => e.PricedTotal).HasPrecision(18, 4);
        });
        mb.Entity<InventoryOwnershipEntity>(b =>
        {
            b.ToTable("InventoryOwnerships", "commercial");
            b.HasIndex(e => new { e.TenantId, e.MaterialCode, e.Status });
            b.Property(e => e.Quantity).HasPrecision(18, 4);
        });
        mb.Entity<ContractReleaseEntity>(b =>
        {
            b.ToTable("ContractReleases", "commercial");
            b.HasIndex(e => new { e.TenantId, e.ContractId, e.ReleaseNumber }).IsUnique();
            b.Property(e => e.AmountOrQty).HasPrecision(18, 4);
        });
        mb.Entity<SubcontractComponentEntity>(b =>
        {
            b.ToTable("SubcontractComponents", "commercial");
            b.HasIndex(e => new { e.TenantId, e.ParentMaterialCode, e.WorkOrderNumber });
            b.Property(e => e.QuantityConsumed).HasPrecision(18, 4);
        });

        // ── manufacturing / logistics (Phase 6) ────────────────────────────
        mb.Entity<VariantSelectionSnapshotEntity>(b =>
        {
            b.ToTable("VariantSelectionSnapshots", "mfg");
            b.HasIndex(e => new { e.TenantId, e.ClassCode, e.ProductCode });
            b.Property(e => e.ResolvedPrice).HasPrecision(18, 4);
        });
        mb.Entity<EngineeringChangeRevisionEntity>(b =>
        {
            b.ToTable("EngineeringChangeRevisions", "mfg");
            b.HasIndex(e => new { e.TenantId, e.TargetMaterialCode, e.Revision }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.TargetMaterialCode, e.EffectivityFrom });
        });
        mb.Entity<WarehouseHandlingUnitEntity>(b =>
        {
            b.ToTable("WarehouseHandlingUnits", "mfg");
            b.HasIndex(e => new { e.TenantId, e.HuNumber }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.ParentHuId });
            b.Property(e => e.Quantity).HasPrecision(18, 4);
        });
        mb.Entity<WarehouseTaskEntity>(b =>
        {
            b.ToTable("WarehouseTasks", "mfg");
            b.HasIndex(e => new { e.TenantId, e.TaskNumber }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.Status, e.TaskType });
            b.Property(e => e.Quantity).HasPrecision(18, 4);
        });
        mb.Entity<RecallTraversalEntity>(b =>
        {
            b.ToTable("RecallTraversals", "mfg");
            b.HasIndex(e => new { e.TenantId, e.RecallNumber }).IsUnique();
        });
        mb.Entity<TransportLoadEntity>(b =>
        {
            b.ToTable("TransportLoads", "mfg");
            b.HasIndex(e => new { e.TenantId, e.LoadNumber }).IsUnique();
            b.Property(e => e.WeightKg).HasPrecision(18, 4);
            b.Property(e => e.VolumeM3).HasPrecision(18, 4);
            b.Property(e => e.FreightRate).HasPrecision(18, 4);
        });
        mb.Entity<FreightRateEntity>(b =>
        {
            b.ToTable("FreightRates", "mfg");
            b.HasIndex(e => new { e.TenantId, e.CarrierCode, e.Origin, e.Destination, e.Mode });
            b.Property(e => e.BaseRate).HasPrecision(18, 4);
            b.Property(e => e.PerKgRate).HasPrecision(18, 4);
        });

        // ── HR / CRM / analytics (Phase 7) ─────────────────────────────────
        mb.Entity<RecruitmentRequisitionEntity>(b =>
        {
            b.ToTable("RecruitmentRequisitions", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.RequisitionNumber }).IsUnique();
        });
        mb.Entity<CandidateEntity>(b =>
        {
            b.ToTable("Candidates", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.RequisitionId, e.Email }).IsUnique();
            b.Property(e => e.Score).HasPrecision(9, 4);
        });
        mb.Entity<TalentReviewEntity>(b =>
        {
            b.ToTable("TalentReviews", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.EmployeeCode, e.ReviewPeriod }).IsUnique();
        });
        mb.Entity<TravelRequestEntity>(b =>
        {
            b.ToTable("TravelRequests", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.EmployeeCode, e.Status });
            b.Property(e => e.EstimatedCost).HasPrecision(18, 4);
        });
        mb.Entity<CrmConsentEntity>(b =>
        {
            b.ToTable("CrmConsents", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.SubjectKey, e.Channel, e.Purpose }).IsUnique();
        });
        mb.Entity<CrmSuppressionEntity>(b =>
        {
            b.ToTable("CrmSuppressions", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.SubjectKey, e.Channel, e.Status });
        });
        mb.Entity<CampaignSendLogEntity>(b =>
        {
            b.ToTable("CampaignSendLogs", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.JourneyId, e.SubjectKey, e.Channel }).IsUnique();
        });
        mb.Entity<SemanticQueryBudgetEntity>(b =>
        {
            b.ToTable("SemanticQueryBudgets", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.MetricCode }).IsUnique();
        });
        mb.Entity<ModelLifecycleEntity>(b =>
        {
            b.ToTable("ModelLifecycles", "hrcrm");
            b.HasIndex(e => new { e.TenantId, e.ModelName, e.Status });
            b.Property(e => e.DriftScore).HasPrecision(9, 4);
            b.Property(e => e.QualityScore).HasPrecision(9, 4);
        });

        // ── platform (Phase 8) ─────────────────────────────────────────────
        mb.Entity<CustomSchemaVersionEntity>(b =>
        {
            b.ToTable("CustomSchemaVersions", "platform");
            b.HasIndex(e => new { e.TenantId, e.TargetEntity, e.Version }).IsUnique();
        });
        mb.Entity<CustomSchemaMigrationEntity>(b =>
        {
            b.ToTable("CustomSchemaMigrations", "platform");
            b.HasIndex(e => new { e.TenantId, e.TargetEntity, e.FromVersion, e.ToVersion }).IsUnique();
        });
        mb.Entity<ConnectorOutboundAttemptEntity>(b =>
        {
            b.ToTable("ConnectorOutboundAttempts", "platform");
            b.HasIndex(e => new { e.TenantId, e.ConnectorCode, e.CreatedAt });
        });
        mb.Entity<ConnectorDeadLetterEntity>(b =>
        {
            b.ToTable("ConnectorDeadLetters", "platform");
            b.HasIndex(e => new { e.TenantId, e.ConnectorCode, e.Status });
        });
        mb.Entity<MobileDeviceRegistrationEntity>(b =>
        {
            b.ToTable("MobileDeviceRegistrations", "platform");
            b.HasIndex(e => new { e.TenantId, e.DeviceId }).IsUnique();
        });
        mb.Entity<OfflineSyncConflictEntity>(b =>
        {
            b.ToTable("OfflineSyncConflicts", "platform");
            b.HasIndex(e => new { e.TenantId, e.DeviceId, e.Status });
            b.HasIndex(e => new { e.TenantId, e.EntityType, e.RecordId });
        });
    }
}
