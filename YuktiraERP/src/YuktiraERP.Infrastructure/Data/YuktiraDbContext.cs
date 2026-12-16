using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Audit;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Domain.Costing;
using YuktiraERP.Core.Domain.Finance;
using YuktiraERP.Core.Domain.Inventory;
using YuktiraERP.Core.Domain.MasterData;
using YuktiraERP.Core.Domain.Planning;
using YuktiraERP.Core.Domain.Procurement;
using YuktiraERP.Core.Domain.Sales;
using YuktiraERP.Core.Domain.Security;
using YuktiraERP.Infrastructure.Data.Configurations;
using YuktiraERP.Infrastructure.Data.Entities;
using TenantEntity = YuktiraERP.Infrastructure.Data.Entities.TenantEntity;

namespace YuktiraERP.Infrastructure.Data;

public class YuktiraDbContext : DbContext
{
    private readonly YuktiraERP.Core.Interfaces.ITenantContext? _tenantContext;
    public Guid? TenantId { get; set; }
    private Guid? EffectiveTenantId => TenantId ?? (_tenantContext != null && _tenantContext.TenantId != Guid.Empty ? _tenantContext.TenantId : null);

    public YuktiraDbContext(DbContextOptions<YuktiraDbContext> options, YuktiraERP.Core.Interfaces.ITenantContext? tenantContext = null)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    // MM
    public DbSet<MaterialMasterEntity> MaterialMasters => Set<MaterialMasterEntity>();
    public DbSet<VendorEntity> Vendors => Set<VendorEntity>();
    public DbSet<PurchaseRequisitionEntity> PurchaseRequisitions => Set<PurchaseRequisitionEntity>();
    public DbSet<PurchaseOrderEntity> PurchaseOrders => Set<PurchaseOrderEntity>();
    public DbSet<GoodsReceiptEntity> GoodsReceipts => Set<GoodsReceiptEntity>();
    public DbSet<StockItemEntity> StockItems => Set<StockItemEntity>();
    public DbSet<InvoiceVerificationEntity> InvoiceVerifications => Set<InvoiceVerificationEntity>();
    // SD
    public DbSet<CustomerEntity> Customers => Set<CustomerEntity>();
    public DbSet<SalesOrderEntity> SalesOrders => Set<SalesOrderEntity>();
    public DbSet<SalesOrderLineEntity> SalesOrderLines => Set<SalesOrderLineEntity>();
    public DbSet<InquiryEntity> Inquiries => Set<InquiryEntity>();
    public DbSet<QuotationEntity> Quotations => Set<QuotationEntity>();
    public DbSet<DeliveryEntity> Deliveries => Set<DeliveryEntity>();
    public DbSet<BillingDocumentEntity> BillingDocuments => Set<BillingDocumentEntity>();
    // PP
    public DbSet<ProductionPlanEntity> ProductionPlans => Set<ProductionPlanEntity>();
    public DbSet<BillOfMaterialEntity> BillOfMaterials => Set<BillOfMaterialEntity>();
    public DbSet<ProductionRoutingEntity> ProductionRoutings => Set<ProductionRoutingEntity>();
    public DbSet<WorkCenterEntity> WorkCenters => Set<WorkCenterEntity>();
    public DbSet<ProductionOrderEntity> ProductionOrders => Set<ProductionOrderEntity>();
    public DbSet<ProductionOrderItemEntity> ProductionOrderItems => Set<ProductionOrderItemEntity>();
    public DbSet<MaterialStagingEntity> MaterialStagings => Set<MaterialStagingEntity>();
    public DbSet<OrderConfirmationEntity> OrderConfirmations => Set<OrderConfirmationEntity>();
    // QM
    public DbSet<InspectionLotEntity> InspectionLots => Set<InspectionLotEntity>();
    public DbSet<InspectionPlanEntity> InspectionPlans => Set<InspectionPlanEntity>();
    public DbSet<MicMasterEntity> MicMasters => Set<MicMasterEntity>();
    public DbSet<QmInspectionPlanHeaderEntity> QmInspectionPlanHeaders => Set<QmInspectionPlanHeaderEntity>();
    public DbSet<QmInspectionPlanOperationEntity> QmInspectionPlanOperations => Set<QmInspectionPlanOperationEntity>();
    public DbSet<QmInspectionPlanMicEntity> QmInspectionPlanMics => Set<QmInspectionPlanMicEntity>();
    public DbSet<QmAuditLogEntity> QmAuditLogs => Set<QmAuditLogEntity>();
    public DbSet<QmVendorRatingEntity> QmVendorRatings => Set<QmVendorRatingEntity>();
    public DbSet<InspectionResultEntity> InspectionResults => Set<InspectionResultEntity>();
    public DbSet<UsageDecisionEntity> UsageDecisions => Set<UsageDecisionEntity>();
    public DbSet<QualityNotificationEntity> QualityNotifications => Set<QualityNotificationEntity>();
    public DbSet<QualityNotificationTaskEntity> QualityNotificationTasks => Set<QualityNotificationTaskEntity>();
    public DbSet<InspectionResultDetailEntity> InspectionResultDetails => Set<InspectionResultDetailEntity>();
    public DbSet<UsageDecisionDetailEntity> UsageDecisionDetails => Set<UsageDecisionDetailEntity>();
    public DbSet<QMMasterDataEntity> QMMasterDatas => Set<QMMasterDataEntity>();
    public DbSet<QMInspectionConfigEntity> QMInspectionConfigs => Set<QMInspectionConfigEntity>();
    public DbSet<CertificateOfAnalysisEntity> CertificatesOfAnalysis => Set<CertificateOfAnalysisEntity>();
    public DbSet<NonConformanceEntity> NonConformances => Set<NonConformanceEntity>();
    public DbSet<CAPAEntity> Capas => Set<CAPAEntity>();
    public DbSet<HandlingUnitEntity> HandlingUnits => Set<HandlingUnitEntity>();
    public DbSet<LabAnalysisEntity> LabAnalyses => Set<LabAnalysisEntity>();
    public DbSet<CoaGenerationLogEntity> CoaGenerationLogs => Set<CoaGenerationLogEntity>();
    // WM
    public DbSet<WarehouseTransferEntity> WarehouseTransfers => Set<WarehouseTransferEntity>();
    public DbSet<StorageLocationEntity> StorageLocations => Set<StorageLocationEntity>();
    public DbSet<BinEntity> Bins => Set<BinEntity>();
    public DbSet<TransferOrderEntity> TransferOrders => Set<TransferOrderEntity>();
    public DbSet<WaveEntity> Waves => Set<WaveEntity>();
    public DbSet<InventoryCountEntity> InventoryCounts => Set<InventoryCountEntity>();
    // FI
    public DbSet<JournalEntryEntity> JournalEntries => Set<JournalEntryEntity>();
    public DbSet<APEntryEntity> APEntries => Set<APEntryEntity>();
    public DbSet<AREntryEntity> AREntries => Set<AREntryEntity>();
    public DbSet<FixedAssetEntity> FixedAssets => Set<FixedAssetEntity>();
    // CO - Controlling
    public DbSet<CostCenterEntity> CostCenters => Set<CostCenterEntity>();
    public DbSet<CostElementEntity> CostElements => Set<CostElementEntity>();
    public DbSet<ProfitCenterEntity> ProfitCenters => Set<ProfitCenterEntity>();
    public DbSet<InternalOrderEntity> InternalOrders => Set<InternalOrderEntity>();
    // PS - Project System
    public DbSet<ProjectEntity> Projects => Set<ProjectEntity>();
    public DbSet<ProjectTaskEntity> ProjectTasks => Set<ProjectTaskEntity>();
    public DbSet<TimesheetEntryEntity> TimesheetEntries => Set<TimesheetEntryEntity>();
    // PM - Plant Maintenance
    public DbSet<EquipmentEntity> Equipments => Set<EquipmentEntity>();
    public DbSet<FunctionalLocationEntity> FunctionalLocations => Set<FunctionalLocationEntity>();
    public DbSet<MaintenanceNotificationEntity> MaintenanceNotifications => Set<MaintenanceNotificationEntity>();
    public DbSet<MaintenancePlanEntity> MaintenancePlans => Set<MaintenancePlanEntity>();
    public DbSet<MaintenanceOrderEntity> MaintenanceOrders => Set<MaintenanceOrderEntity>();
    public DbSet<SparePartEntity> SpareParts => Set<SparePartEntity>();
    // HR
    public DbSet<EmployeeEntity> Employees => Set<EmployeeEntity>();
    public DbSet<LeaveRequestEntity> LeaveRequests => Set<LeaveRequestEntity>();
    public DbSet<PayrollEntryEntity> PayrollEntries => Set<PayrollEntryEntity>();
    public DbSet<AttendanceEntity> Attendances => Set<AttendanceEntity>();
    public DbSet<AppraisalEntity> Appraisals => Set<AppraisalEntity>();
    public DbSet<OrgUnitEntity> OrgUnits => Set<OrgUnitEntity>();
    public DbSet<TimeEntryEntity> TimeEntries => Set<TimeEntryEntity>();
    public DbSet<RecruitmentEntity> Recruitments => Set<RecruitmentEntity>();
    // CRM
    public DbSet<LeadEntity> Leads => Set<LeadEntity>();
    public DbSet<OpportunityEntity> Opportunities => Set<OpportunityEntity>();
    public DbSet<ContactEntity> Contacts => Set<ContactEntity>();
    public DbSet<CampaignEntity> Campaigns => Set<CampaignEntity>();
    public DbSet<ServiceTicketEntity> ServiceTickets => Set<ServiceTicketEntity>();
    public DbSet<CrmAccountEntity> CrmAccounts => Set<CrmAccountEntity>();
    public DbSet<SalesPipelineEntity> SalesPipelines => Set<SalesPipelineEntity>();
    // LIMS
    public DbSet<SampleEntity> Samples => Set<SampleEntity>();
    public DbSet<TestResultEntity> TestResults => Set<TestResultEntity>();
    public DbSet<SpecificationEntity> Specifications => Set<SpecificationEntity>();
    public DbSet<InstrumentEntity> Instruments => Set<InstrumentEntity>();
    // BI
    public DbSet<BIReportEntity> BIReports => Set<BIReportEntity>();
    public DbSet<DashboardEntity> Dashboards => Set<DashboardEntity>();
    public DbSet<KpiSnapshotEntity> KpiSnapshots => Set<KpiSnapshotEntity>();
    // Audit
    public DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();
    // Notifications
    public DbSet<NotificationEntity> Notifications => Set<NotificationEntity>();
    // Accounting
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();
    public DbSet<GeneralLedgerEntryEntity> GeneralLedgerEntries => Set<GeneralLedgerEntryEntity>();
    public DbSet<TaxCodeEntity> TaxCodes => Set<TaxCodeEntity>();
    public DbSet<TaxTransactionEntity> TaxTransactions => Set<TaxTransactionEntity>();
    public DbSet<CurrencyEntity> Currencies => Set<CurrencyEntity>();
    public DbSet<ExchangeRateEntity> ExchangeRates => Set<ExchangeRateEntity>();
    public DbSet<MessageDeliveryEntity> MessageDeliveries => Set<MessageDeliveryEntity>();
    public DbSet<CostAllocationRuleEntity> CostAllocationRules => Set<CostAllocationRuleEntity>();
    public DbSet<CostAllocationRunEntity> CostAllocationRuns => Set<CostAllocationRunEntity>();
    public DbSet<CostAllocationDetailEntity> CostAllocationDetails => Set<CostAllocationDetailEntity>();
    public DbSet<LanguageEntity> Languages => Set<LanguageEntity>();
    public DbSet<TranslationEntity> Translations => Set<TranslationEntity>();
    // Cross-cutting
    public DbSet<ApprovalRequestEntity> ApprovalRequests => Set<ApprovalRequestEntity>();
    public DbSet<CustomFieldEntity> CustomFields => Set<CustomFieldEntity>();
    public DbSet<AdminUserEntity> AdminUsers => Set<AdminUserEntity>();
    public DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    public DbSet<RefreshTokenEntity> RefreshTokens => Set<RefreshTokenEntity>();
    public DbSet<TenantSettingEntity> TenantSettings => Set<TenantSettingEntity>();
    public DbSet<SystemConfigEntity> SystemConfigs => Set<SystemConfigEntity>();
    // Integration
    public DbSet<WebhookEntity> Webhooks => Set<WebhookEntity>();
    public DbSet<EdiTradingPartnerEntity> EdiTradingPartners => Set<EdiTradingPartnerEntity>();
    public DbSet<EdiAcknowledgmentEntity> EdiAcknowledgmentLogs => Set<EdiAcknowledgmentEntity>();
    public DbSet<ApiClientEntity> ApiClients => Set<ApiClientEntity>();
    public DbSet<IntegrationQueueEntity> IntegrationQueues => Set<IntegrationQueueEntity>();
    public DbSet<IntegrationDeadLetterEntity> IntegrationDeadLetters => Set<IntegrationDeadLetterEntity>();
    public DbSet<WebhookDeliveryLogEntity> WebhookDeliveryLogs => Set<WebhookDeliveryLogEntity>();
    public DbSet<IntegrationConnectionEntity> IntegrationConnections => Set<IntegrationConnectionEntity>();
    public DbSet<SyncJobEntity> SyncJobs => Set<SyncJobEntity>();
    public DbSet<SyncLogEntity> SyncLogs => Set<SyncLogEntity>();
    public DbSet<MappingRuleEntity> MappingRules => Set<MappingRuleEntity>();
    // Plugins
    public DbSet<PluginEntity> Plugins => Set<PluginEntity>();
    public DbSet<PluginSettingEntity> PluginSettings => Set<PluginSettingEntity>();
    public DbSet<PluginTenantPermissionEntity> PluginTenantPermissions => Set<PluginTenantPermissionEntity>();
    public DbSet<NumberRangeDefinitionEntity> NumberRangeDefinitions => Set<NumberRangeDefinitionEntity>();
    public DbSet<DocumentLockEntity> DocumentLocks => Set<DocumentLockEntity>();
    public DbSet<StatusTransitionRuleEntity> StatusTransitionRules => Set<StatusTransitionRuleEntity>();
    public DbSet<DocumentStatusLogEntity> DocumentStatusLogs => Set<DocumentStatusLogEntity>();
    public DbSet<ExceptionWorklistItemEntity> ExceptionWorklistItems => Set<ExceptionWorklistItemEntity>();
    public DbSet<AutomationRuleEntity> AutomationRules => Set<AutomationRuleEntity>();
    public DbSet<AutomationLogEntity> AutomationLogs => Set<AutomationLogEntity>();
    public DbSet<ScheduledJobEntity> ScheduledJobs => Set<ScheduledJobEntity>();
    public DbSet<JobRunHistoryEntity> JobRunHistories => Set<JobRunHistoryEntity>();
    public DbSet<ElectronicSignatureEntity> ElectronicSignatures => Set<ElectronicSignatureEntity>();
    public DbSet<DraftDocumentEntity> DraftDocuments => Set<DraftDocumentEntity>();
    public DbSet<ValueHelpUsageEntity> ValueHelpUsages => Set<ValueHelpUsageEntity>();
    public DbSet<DocumentFieldControlEntity> DocumentFieldControls => Set<DocumentFieldControlEntity>();
    public DbSet<SelectionVariantEntity> SelectionVariants => Set<SelectionVariantEntity>();
    public DbSet<MassChangeRunEntity> MassChangeRuns => Set<MassChangeRunEntity>();
    public DbSet<OfflineQueueEntryEntity> OfflineQueueEntries => Set<OfflineQueueEntryEntity>();
    public DbSet<OutputRuleEntity> OutputRules => Set<OutputRuleEntity>();
    public DbSet<MigrationLoadEntity> MigrationLoads => Set<MigrationLoadEntity>();
    public DbSet<ApprovalDelegationEntity> ApprovalDelegations => Set<ApprovalDelegationEntity>();
    public DbSet<FirefighterSessionEntity> FirefighterSessions => Set<FirefighterSessionEntity>();
    // Transaction Codes
    public DbSet<MigrationEntity> Migrations => Set<MigrationEntity>();
    public DbSet<TransactionCodeEntity> TransactionCodes => Set<TransactionCodeEntity>();
    public DbSet<TransactionPermissionEntity> TransactionPermissions => Set<TransactionPermissionEntity>();
    public DbSet<TransactionLogEntity> TransactionLogs => Set<TransactionLogEntity>();
    // T-Code Generator
    public DbSet<TCodeDefinitionEntity> TCodeDefinitions => Set<TCodeDefinitionEntity>();
    public DbSet<TCodeFieldEntity> TCodeFields => Set<TCodeFieldEntity>();
    public DbSet<TCodeDataEntity> TCodeData => Set<TCodeDataEntity>();
    // Customization
    public DbSet<CustomizationTCodeFieldEntity> CustomizationTCodeFields => Set<CustomizationTCodeFieldEntity>();
    public DbSet<CustomizationTCodeLayoutEntity> CustomizationTCodeLayouts => Set<CustomizationTCodeLayoutEntity>();
    // MRP Extensions
    public DbSet<MrpRunHistoryEntity> MrpRunHistories => Set<MrpRunHistoryEntity>();
    public DbSet<MrpExceptionMessageEntity> MrpExceptionMessages => Set<MrpExceptionMessageEntity>();
    public DbSet<PlantEntity> Plants => Set<PlantEntity>();
    public DbSet<VendorLeadTimeEntity> VendorLeadTimes => Set<VendorLeadTimeEntity>();
    public DbSet<MrpCapacityLevelEntity> MrpCapacityLevels => Set<MrpCapacityLevelEntity>();
    // Workflow
    public DbSet<WorkflowDefinitionEntity> WorkflowDefinitions => Set<WorkflowDefinitionEntity>();
    public DbSet<WorkflowNodeEntity> WorkflowNodes => Set<WorkflowNodeEntity>();
    public DbSet<WorkflowEdgeEntity> WorkflowEdges => Set<WorkflowEdgeEntity>();
    public DbSet<WorkflowInstanceEntity> WorkflowInstances => Set<WorkflowInstanceEntity>();
    public DbSet<WorkflowHistoryEntity> WorkflowHistories => Set<WorkflowHistoryEntity>();
    // Stock movements + finance loop
    public DbSet<StockMovementEntity> StockMovements => Set<StockMovementEntity>();
    // Batch & Serial Lifecycle Management
    public DbSet<BatchEntity> Batches => Set<BatchEntity>();
    public DbSet<SerialNumberEntity> SerialNumbers => Set<SerialNumberEntity>();
    public DbSet<BatchMovementEntity> BatchMovements => Set<BatchMovementEntity>();
    public DbSet<RecallEntity> Recalls => Set<RecallEntity>();
    public DbSet<FiscalPeriodEntity> FiscalPeriods => Set<FiscalPeriodEntity>();
    public DbSet<AccountDeterminationRuleEntity> AccountDeterminationRules => Set<AccountDeterminationRuleEntity>();
    public DbSet<OrgStructureEntity> OrgStructures => Set<OrgStructureEntity>();
    public DbSet<TransportPackageEntity> TransportPackages => Set<TransportPackageEntity>();
    public DbSet<TenantIdentityProviderEntity> TenantIdentityProviders => Set<TenantIdentityProviderEntity>();
    public DbSet<MfaRecoveryCodeEntity> MfaRecoveryCodes => Set<MfaRecoveryCodeEntity>();
    public DbSet<WebAuthnCredentialEntity> WebAuthnCredentials => Set<WebAuthnCredentialEntity>();
    public DbSet<OrgAuthorizationRuleEntity> OrgAuthorizationRules => Set<OrgAuthorizationRuleEntity>();
    public DbSet<OAuthClientScopeEntity> OAuthClientScopes => Set<OAuthClientScopeEntity>();
    public DbSet<GdprConsentAndRequestEntity> GdprConsentAndRequests => Set<GdprConsentAndRequestEntity>();
    public DbSet<LedgerGroupEntity> LedgerGroups => Set<LedgerGroupEntity>();
    public DbSet<LedgerPostingEntity> LedgerPostings => Set<LedgerPostingEntity>();
    public DbSet<BankStatementImportEntity> BankStatementImports => Set<BankStatementImportEntity>();
    public DbSet<ParsedBankStatementLineEntity> ParsedBankStatementLines => Set<ParsedBankStatementLineEntity>();
    public DbSet<RevenueContractEntity> RevenueContracts => Set<RevenueContractEntity>();
    public DbSet<RevenueObligationEntity> RevenueObligations => Set<RevenueObligationEntity>();
    public DbSet<LeaseContractEntity> LeaseContracts => Set<LeaseContractEntity>();
    public DbSet<FixedAssetEventEntity> FixedAssetEvents => Set<FixedAssetEventEntity>();
    public DbSet<CloseCockpitTaskEntity> CloseCockpitTasks => Set<CloseCockpitTaskEntity>();
    public DbSet<ConsolidationRuleEntity> ConsolidationRules => Set<ConsolidationRuleEntity>();
    public DbSet<BudgetCommitmentEntity> BudgetCommitments => Set<BudgetCommitmentEntity>();
    public DbSet<RebateAgreementEntity> RebateAgreements => Set<RebateAgreementEntity>();
    public DbSet<ProductAllocationRuleEntity> ProductAllocationRules => Set<ProductAllocationRuleEntity>();
    public DbSet<SalesContractScheduleEntity> SalesContractSchedules => Set<SalesContractScheduleEntity>();
    public DbSet<ProcurementRfxEntity> ProcurementRfx => Set<ProcurementRfxEntity>();
    public DbSet<ProcurementBidEntity> ProcurementBids => Set<ProcurementBidEntity>();
    public DbSet<ProcurementContractEntity> ProcurementContracts => Set<ProcurementContractEntity>();
    public DbSet<SupplierEvaluationEntity> SupplierEvaluations => Set<SupplierEvaluationEntity>();
    public DbSet<ProductCostEstimateEntity> ProductCostEstimates => Set<ProductCostEstimateEntity>();
    public DbSet<VariantClassEntity> VariantClasses => Set<VariantClassEntity>();
    public DbSet<EngineeringChangeOrderEntity> EngineeringChangeOrders => Set<EngineeringChangeOrderEntity>();
    public DbSet<KanbanControlCycleEntity> KanbanControlCycles => Set<KanbanControlCycleEntity>();
    public DbSet<SerializationEpcisEventEntity> SerializationEpcisEvents => Set<SerializationEpcisEventEntity>();
    public DbSet<FreightOrderEntity> FreightOrders => Set<FreightOrderEntity>();
    public DbSet<DemandPlanEntity> DemandPlans => Set<DemandPlanEntity>();
    public DbSet<MesOutboxSyncEntity> MesOutboxSyncs => Set<MesOutboxSyncEntity>();
    public DbSet<ShiftRosterEntity> ShiftRosters => Set<ShiftRosterEntity>();
    public DbSet<ExpenseClaimEntity> ExpenseClaims => Set<ExpenseClaimEntity>();
    public DbSet<OnboardingChecklistEntity> OnboardingChecklists => Set<OnboardingChecklistEntity>();
    public DbSet<LearningRecordEntity> LearningRecords => Set<LearningRecordEntity>();
    public DbSet<PayrollPackRunEntity> PayrollPackRuns => Set<PayrollPackRunEntity>();
    public DbSet<MarketingJourneyEntity> MarketingJourneys => Set<MarketingJourneyEntity>();
    public DbSet<SemanticMetricDefinitionEntity> SemanticMetricDefinitions => Set<SemanticMetricDefinitionEntity>();
    public DbSet<ForecastModelRegistryEntity> ForecastModelRegistries => Set<ForecastModelRegistryEntity>();
    public DbSet<CustomEntityFieldEntity> CustomEntityFields => Set<CustomEntityFieldEntity>();
    public DbSet<CustomFieldValueEntity> CustomFieldValues => Set<CustomFieldValueEntity>();
    public DbSet<IntegrationConnectorConfigEntity> IntegrationConnectorConfigs => Set<IntegrationConnectorConfigEntity>();
    public DbSet<OutboundEventSubscriptionEntity> OutboundEventSubscriptions => Set<OutboundEventSubscriptionEntity>();
    public DbSet<TenantTranslationOverrideEntity> TenantTranslationOverrides => Set<TenantTranslationOverrideEntity>();
    public DbSet<BankReconciliationEntity> BankReconciliations => Set<BankReconciliationEntity>();
    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();
    public DbSet<DepreciationScheduleEntity> DepreciationSchedules => Set<DepreciationScheduleEntity>();
    public DbSet<ApprovalStepEntity> ApprovalSteps => Set<ApprovalStepEntity>();
    // Wave 2 depth (Phases 4-8)
    public DbSet<ConsolidationOwnershipEntity> ConsolidationOwnerships => Set<ConsolidationOwnershipEntity>();
    public DbSet<ConsolidationRunEntity> ConsolidationRuns => Set<ConsolidationRunEntity>();
    public DbSet<ConsolidationRunLineEntity> ConsolidationRunLines => Set<ConsolidationRunLineEntity>();
    public DbSet<ConsolidationIntercompanyEntity> ConsolidationIntercompanys => Set<ConsolidationIntercompanyEntity>();
    public DbSet<AssetComponentEntity> AssetComponents => Set<AssetComponentEntity>();
    public DbSet<ComponentDepreciationLineEntity> ComponentDepreciationLines => Set<ComponentDepreciationLineEntity>();
    public DbSet<BudgetLineEntity> BudgetLines => Set<BudgetLineEntity>();
    public DbSet<BudgetEncumbranceEntity> BudgetEncumbrances => Set<BudgetEncumbranceEntity>();
    public DbSet<ImportQuarantineEntity> ImportQuarantines => Set<ImportQuarantineEntity>();
    public DbSet<StatutoryArtifactEntity> StatutoryArtifacts => Set<StatutoryArtifactEntity>();
    public DbSet<AtpReservationEntity> AtpReservations => Set<AtpReservationEntity>();
    public DbSet<CpQRuleEntity> CpQRules => Set<CpQRuleEntity>();
    public DbSet<CpQQuoteSnapshotEntity> CpQQuoteSnapshots => Set<CpQQuoteSnapshotEntity>();
    public DbSet<InventoryOwnershipEntity> InventoryOwnerships => Set<InventoryOwnershipEntity>();
    public DbSet<ContractReleaseEntity> ContractReleases => Set<ContractReleaseEntity>();
    public DbSet<SubcontractComponentEntity> SubcontractComponents => Set<SubcontractComponentEntity>();
    public DbSet<VariantSelectionSnapshotEntity> VariantSelectionSnapshots => Set<VariantSelectionSnapshotEntity>();
    public DbSet<EngineeringChangeRevisionEntity> EngineeringChangeRevisions => Set<EngineeringChangeRevisionEntity>();
    public DbSet<WarehouseHandlingUnitEntity> WarehouseHandlingUnits => Set<WarehouseHandlingUnitEntity>();
    public DbSet<WarehouseTaskEntity> WarehouseTasks => Set<WarehouseTaskEntity>();
    public DbSet<RecallTraversalEntity> RecallTraversals => Set<RecallTraversalEntity>();
    public DbSet<TransportLoadEntity> TransportLoads => Set<TransportLoadEntity>();
    public DbSet<FreightRateEntity> FreightRates => Set<FreightRateEntity>();
    public DbSet<RecruitmentRequisitionEntity> RecruitmentRequisitions => Set<RecruitmentRequisitionEntity>();
    public DbSet<CandidateEntity> Candidates => Set<CandidateEntity>();
    public DbSet<TalentReviewEntity> TalentReviews => Set<TalentReviewEntity>();
    public DbSet<TravelRequestEntity> TravelRequests => Set<TravelRequestEntity>();
    public DbSet<CrmConsentEntity> CrmConsents => Set<CrmConsentEntity>();
    public DbSet<CrmSuppressionEntity> CrmSuppressions => Set<CrmSuppressionEntity>();
    public DbSet<CampaignSendLogEntity> CampaignSendLogs => Set<CampaignSendLogEntity>();
    public DbSet<SemanticQueryBudgetEntity> SemanticQueryBudgets => Set<SemanticQueryBudgetEntity>();
    public DbSet<ModelLifecycleEntity> ModelLifecycles => Set<ModelLifecycleEntity>();
    public DbSet<CustomSchemaVersionEntity> CustomSchemaVersions => Set<CustomSchemaVersionEntity>();
    public DbSet<CustomSchemaMigrationEntity> CustomSchemaMigrations => Set<CustomSchemaMigrationEntity>();
    public DbSet<ConnectorOutboundAttemptEntity> ConnectorOutboundAttempts => Set<ConnectorOutboundAttemptEntity>();
    public DbSet<ConnectorDeadLetterEntity> ConnectorDeadLetters => Set<ConnectorDeadLetterEntity>();
    public DbSet<MobileDeviceRegistrationEntity> MobileDeviceRegistrations => Set<MobileDeviceRegistrationEntity>();
    public DbSet<OfflineSyncConflictEntity> OfflineSyncConflicts => Set<OfflineSyncConflictEntity>();
    // Movement Type Registry (MIGO)
    public DbSet<MovementTypeEntity> MovementTypes => Set<MovementTypeEntity>();
    public DbSet<MovementTypeCategoryEntity> MovementTypeCategories => Set<MovementTypeCategoryEntity>();
    public DbSet<MovementTypeStockTypeEntity> MovementTypeStockTypes => Set<MovementTypeStockTypeEntity>();
    public DbSet<MovementTypePostingRuleEntity> MovementTypePostingRules => Set<MovementTypePostingRuleEntity>();
    public DbSet<MovementTypeIntegrationEntity> MovementTypeIntegrations => Set<MovementTypeIntegrationEntity>();
    public DbSet<MovementDocumentEntity> MovementDocuments => Set<MovementDocumentEntity>();
    public DbSet<MovementDocumentLineEntity> MovementDocumentLines => Set<MovementDocumentLineEntity>();
    public DbSet<MovementTypeWorkflowEntity> MovementTypeWorkflows => Set<MovementTypeWorkflowEntity>();
    // Procure-to-Pay
    public DbSet<PurchaseRequisitionItemEntity> PurchaseRequisitionItems => Set<PurchaseRequisitionItemEntity>();
    public DbSet<PurchaseOrderItemEntity> PurchaseOrderItems => Set<PurchaseOrderItemEntity>();
    public DbSet<DepartmentKeyEntity> DepartmentKeys => Set<DepartmentKeyEntity>();
    public DbSet<ReleaseStrategyEntity> ReleaseStrategies => Set<ReleaseStrategyEntity>();
    public DbSet<ReleaseCodeEntity> ReleaseCodes => Set<ReleaseCodeEntity>();
    // Core UoM
    public DbSet<UomDimensionEntity> UomDimensions => Set<UomDimensionEntity>();
    public DbSet<UnitOfMeasureEntity> UnitsOfMeasure => Set<UnitOfMeasureEntity>();
    public DbSet<MaterialUomConversionEntity> MaterialUomConversions => Set<MaterialUomConversionEntity>();
    // Customer Complaint & Return with Supplier Pass-Through Claim
    public DbSet<CustomerComplaintReturnEntity> CustomerComplaintReturns => Set<CustomerComplaintReturnEntity>();
    public DbSet<ReturnDeliveryEntity> ReturnDeliveries => Set<ReturnDeliveryEntity>();
    public DbSet<QualityInspectionReturnEntity> QualityInspectionReturns => Set<QualityInspectionReturnEntity>();
    public DbSet<ComplaintFinancialPostingEntity> ComplaintFinancialPostings => Set<ComplaintFinancialPostingEntity>();
    public DbSet<SupplierClaimEntity> SupplierClaims => Set<SupplierClaimEntity>();
    public DbSet<SupplierReturnDeliveryEntity> SupplierReturnDeliveries => Set<SupplierReturnDeliveryEntity>();
    public DbSet<ComplaintWorkflowStepEntity> ComplaintWorkflowSteps => Set<ComplaintWorkflowStepEntity>();
    // Phase 1.2: SOX Compliance
    public DbSet<SoxDutyEntity> SoxDuties => Set<SoxDutyEntity>();
    public DbSet<SoxAssignmentEntity> SoxAssignments => Set<SoxAssignmentEntity>();
    public DbSet<SoxViolationEntity> SoxViolations => Set<SoxViolationEntity>();
    public DbSet<ImmutableAuditTrailEntity> ImmutableAuditTrails => Set<ImmutableAuditTrailEntity>();
    // Security Workbench: authorization tracing & t-code authorization mapping
    public DbSet<AuthorizationTraceEntity> AuthorizationTraces => Set<AuthorizationTraceEntity>();
    public DbSet<TCodeAuthCheckEntity> TCodeAuthChecks => Set<TCodeAuthCheckEntity>();
    // Phase 1.1: Universal Journal
    public DbSet<UniversalJournalEntity> UniversalJournals => Set<UniversalJournalEntity>();
    // Phase 1.3: RF Framework
    public DbSet<RFSessionEntity> RFSessions => Set<RFSessionEntity>();
    public DbSet<RFTransactionEntity> RFTransactions => Set<RFTransactionEntity>();
    public DbSet<RFMenuItemEntity> RFMenuItems => Set<RFMenuItemEntity>();
    public DbSet<RFPickTaskEntity> RFPickTasks => Set<RFPickTaskEntity>();
    public DbSet<RFCountTaskEntity> RFCountTasks => Set<RFCountTaskEntity>();
    // Phase 2.1: Wave Pick & Slotting
    public DbSet<WavePickEntity> WavePicks => Set<WavePickEntity>();
    public DbSet<WavePickLineEntity> WavePickLines => Set<WavePickLineEntity>();
    public DbSet<VelocitySlottingEntity> VelocitySlottings => Set<VelocitySlottingEntity>();
    public DbSet<BinMasterEntity> BinMasters => Set<BinMasterEntity>();
    // Phase 2.2: PP/DS Scheduling
    public DbSet<FiniteScheduleEntity> FiniteSchedules => Set<FiniteScheduleEntity>();
    public DbSet<FiniteScheduleOperationEntity> FiniteScheduleOperations => Set<FiniteScheduleOperationEntity>();
    public DbSet<CapacityLoadEntity> CapacityLoads => Set<CapacityLoadEntity>();
    public DbSet<MaterialAvailabilityEntity> MaterialAvailabilities => Set<MaterialAvailabilityEntity>();
    // Phase 2.3: MRP Events
    public DbSet<MrpEventEntity> MrpEvents => Set<MrpEventEntity>();
    public DbSet<MrpEventStreamEntity> MrpEventStreams => Set<MrpEventStreamEntity>();
    public DbSet<MrpPlanningRunEntity> MrpPlanningRuns => Set<MrpPlanningRunEntity>();
    public DbSet<MrpEventSubscriptionEntity> MrpEventSubscriptions => Set<MrpEventSubscriptionEntity>();
    // Phase 3.1: Consolidation
    public DbSet<ConsolidationGroupEntity> ConsolidationGroups => Set<ConsolidationGroupEntity>();
    public DbSet<ConsolidationEntityEntity> ConsolidationEntities => Set<ConsolidationEntityEntity>();
    public DbSet<InterCompanyTransactionEntity> InterCompanyTransactions => Set<InterCompanyTransactionEntity>();
    public DbSet<ConsolidationEliminationEntity> ConsolidationEliminations => Set<ConsolidationEliminationEntity>();
    public DbSet<CurrencyTranslationEntity> CurrencyTranslations => Set<CurrencyTranslationEntity>();
    // Phase 3.2: Localization Tax
    public DbSet<LocalizationCountryEntity> LocalizationCountries => Set<LocalizationCountryEntity>();
    public DbSet<LocalizationTaxConfigEntity> LocalizationTaxConfigs => Set<LocalizationTaxConfigEntity>();
    public DbSet<TaxReturnEntity> TaxReturns => Set<TaxReturnEntity>();
    public DbSet<WithholdingTaxEntity> WithholdingTaxes => Set<WithholdingTaxEntity>();
    // Phase 3.3: AI Gateway
    public DbSet<AiDocumentOcrEntity> AiDocumentOcrs => Set<AiDocumentOcrEntity>();
    public DbSet<AiDocumentTemplateEntity> AiDocumentTemplates => Set<AiDocumentTemplateEntity>();
    public DbSet<AiPredictiveModelEntity> AiPredictiveModels => Set<AiPredictiveModelEntity>();
    public DbSet<AiForecastEntity> AiForecasts => Set<AiForecastEntity>();
    public DbSet<AiAnomalyEntity> AiAnomalies => Set<AiAnomalyEntity>();
    // ATP/CTP - Stock Reservations and Allocations
    public DbSet<StockReservationEntity> StockReservations => Set<StockReservationEntity>();
    public DbSet<StockAllocationEntity> StockAllocations => Set<StockAllocationEntity>();
    // Bank Statement Import
    public DbSet<BankStatementEntity> BankStatements => Set<BankStatementEntity>();
    public DbSet<BankStatementLineEntity> BankStatementLines => Set<BankStatementLineEntity>();
    // Phase 4.1: Pricing Engine & Billing-to-FI
    public DbSet<PricingConditionEntity> PricingConditions => Set<PricingConditionEntity>();
    public DbSet<PricingConditionStepEntity> PricingConditionSteps => Set<PricingConditionStepEntity>();
    public DbSet<BillingDocumentLineEntity> BillingDocumentLines => Set<BillingDocumentLineEntity>();
    // Phase 4.2: UD Reversal & Stock Reversion
    public DbSet<StockBalanceEntity> StockBalances => Set<StockBalanceEntity>();
    public DbSet<InspectionLotAuditEntity> InspectionLotAudits => Set<InspectionLotAuditEntity>();
    // Phase 5: MB Inventory Transaction Suite
    public DbSet<MaterialDocumentHeaderEntity> MaterialDocumentHeaders => Set<MaterialDocumentHeaderEntity>();
    public DbSet<MaterialDocumentItemEntity> MaterialDocumentItems => Set<MaterialDocumentItemEntity>();
    public DbSet<StockMovementHistoryEntity> StockMovementHistory => Set<StockMovementHistoryEntity>();
    public DbSet<StockReservationHeaderEntity> StockReservationHeaders => Set<StockReservationHeaderEntity>();
    public DbSet<StockReservationItemEntity> StockReservationItems => Set<StockReservationItemEntity>();
    public DbSet<InventoryValuationLedgerEntity> InventoryValuationLedger => Set<InventoryValuationLedgerEntity>();
    // V2.0: Event Sourcing & CQRS
    public DbSet<DomainEventEntity> DomainEvents => Set<DomainEventEntity>();
    public DbSet<ReadModelSnapshotEntity> ReadModelSnapshots => Set<ReadModelSnapshotEntity>();
    // V2.0: EDI Transport
    public DbSet<EdiTransmissionEntity> EdiTransmissions => Set<EdiTransmissionEntity>();
    public DbSet<MdnReceiptEntity> MdnReceipts => Set<MdnReceiptEntity>();
    // Module Gap: SD
    public DbSet<SchedulingAgreementEntity> SchedulingAgreements => Set<SchedulingAgreementEntity>();
    public DbSet<ScheduleLineEntity> ScheduleLines => Set<ScheduleLineEntity>();
    public DbSet<RevenueRecognitionScheduleEntity> RevenueRecognitionSchedules => Set<RevenueRecognitionScheduleEntity>();
    // Module Gap: PP
    public DbSet<KanbanBoardEntity> KanbanBoards => Set<KanbanBoardEntity>();
    // Module Gap: FI
    public DbSet<IntercompanyTransactionEntity> IntercompanyTransactions => Set<IntercompanyTransactionEntity>();
    public DbSet<WithholdingTaxEntryEntity> WithholdingTaxEntries => Set<WithholdingTaxEntryEntity>();
    public DbSet<PeriodCloseEntity> PeriodCloses => Set<PeriodCloseEntity>();
    // Module Gap: CO
    public DbSet<ProductCostEntity> ProductCosts => Set<ProductCostEntity>();
    public DbSet<ProfitabilitySegmentEntity> ProfitabilitySegments => Set<ProfitabilitySegmentEntity>();
    public DbSet<TransferPricingEntryEntity> TransferPricingEntries => Set<TransferPricingEntryEntity>();
    // Module Gap: HR
    public DbSet<BenefitsEnrollmentEntity> BenefitsEnrollments => Set<BenefitsEnrollmentEntity>();
    public DbSet<SuccessionPlanEntity> SuccessionPlans => Set<SuccessionPlanEntity>();
    // MDG
    public DbSet<MdgChangeRequestEntity> MdgChangeRequests => Set<MdgChangeRequestEntity>();
    public DbSet<MdgAuditLogEntity> MdgAuditLogs => Set<MdgAuditLogEntity>();
    // Security Import & Role Management
    public DbSet<MasterRoleEntity> MasterRoles => Set<MasterRoleEntity>();
    public DbSet<CompositeRoleEntity> CompositeRoles => Set<CompositeRoleEntity>();
    public DbSet<DerivedRoleEntity> DerivedRoles => Set<DerivedRoleEntity>();
    public DbSet<RoleTCodeAssignmentEntity> RoleTCodeAssignments => Set<RoleTCodeAssignmentEntity>();
    public DbSet<SecurityImportBatchEntity> SecurityImportBatches => Set<SecurityImportBatchEntity>();
    public DbSet<UserRoleAssignmentEntity> UserRoleAssignments => Set<UserRoleAssignmentEntity>();
    // Next-Gen pillars (v2.3.0)
    public DbSet<SxAuditEntity> SxAudits => Set<SxAuditEntity>();
    public DbSet<FinancialEventEntity> FinancialEvents => Set<FinancialEventEntity>();
    public DbSet<EmissionFactorEntity> EmissionFactors => Set<EmissionFactorEntity>();
    public DbSet<EmissionLogEntity> EmissionLogs => Set<EmissionLogEntity>();
    public DbSet<MassBalanceResultEntity> MassBalanceResults => Set<MassBalanceResultEntity>();

    // Core Modular Infrastructure (Governance, Security, Outbox)
    public DbSet<AuditChangeLog> AuditChangeLogs => Set<AuditChangeLog>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<IdentityUser> IdentityUsers => Set<IdentityUser>();
    public DbSet<IdentityRole> IdentityRoles => Set<IdentityRole>();
    public DbSet<IdentityPermission> IdentityPermissions => Set<IdentityPermission>();
    public DbSet<IdentityUserRole> IdentityUserRoles => Set<IdentityUserRole>();
    public DbSet<IdentityRolePermission> IdentityRolePermissions => Set<IdentityRolePermission>();
    public DbSet<SodRuleEntity> SodRules => Set<SodRuleEntity>();
    public DbSet<AuthorizationRule> AuthorizationRules => Set<AuthorizationRule>();

    // Phase 3: Master Data, Inventory, Sales & Procurement
    public DbSet<DocumentReference> DocumentReferences => Set<DocumentReference>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Currency> MasterCurrencies => Set<Currency>();
    public DbSet<CurrencyExchangeRate> MasterCurrencyExchangeRates => Set<CurrencyExchangeRate>();
    public DbSet<MasterItem> MasterItems => Set<MasterItem>();
    public DbSet<UomDefinition> MasterUoms => Set<UomDefinition>();
    public DbSet<UomConversion> MasterUomConversions => Set<UomConversion>();
    public DbSet<Warehouse> MasterWarehouses => Set<Warehouse>();
    public DbSet<WarehouseBin> MasterWarehouseBins => Set<WarehouseBin>();
    public DbSet<BusinessPartner> MasterBusinessPartners => Set<BusinessPartner>();
    public DbSet<BusinessPartnerRole> MasterBusinessPartnerRoles => Set<BusinessPartnerRole>();
    public DbSet<NumberingSeries> MasterNumberingSeries => Set<NumberingSeries>();

    public DbSet<ItemBatch> InventoryBatches => Set<ItemBatch>();
    public DbSet<ItemSerial> InventorySerials => Set<ItemSerial>();
    public DbSet<StockMovement> InventoryStockMovements => Set<StockMovement>();
    public DbSet<InventoryValuation> InventoryValuations => Set<InventoryValuation>();

    public DbSet<SalesQuotation> SalesQuotations => Set<SalesQuotation>();
    public DbSet<SalesQuotationLine> SalesQuotationLines => Set<SalesQuotationLine>();
    public DbSet<SalesOrder> DomainSalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> DomainSalesOrderLines => Set<SalesOrderLine>();
    public DbSet<SalesDelivery> DomainSalesDeliveries => Set<SalesDelivery>();
    public DbSet<SalesDeliveryLine> DomainSalesDeliveryLines => Set<SalesDeliveryLine>();
    public DbSet<SalesInvoice> DomainSalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> DomainSalesInvoiceLines => Set<SalesInvoiceLine>();

    public DbSet<PurchaseOrder> DomainPurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> DomainPurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceiptPo> DomainGoodsReceiptPos => Set<GoodsReceiptPo>();
    public DbSet<GoodsReceiptPoLine> DomainGoodsReceiptPoLines => Set<GoodsReceiptPoLine>();
    public DbSet<ApInvoice> DomainApInvoices => Set<ApInvoice>();
    public DbSet<ApInvoiceLine> DomainApInvoiceLines => Set<ApInvoiceLine>();

    // Phase 4: Finance, Costing, Planning
    public DbSet<ChartOfAccount> DomainChartOfAccounts => Set<ChartOfAccount>();
    public DbSet<JournalEntry> DomainJournalEntries => Set<JournalEntry>();
    public DbSet<JournalEntryLine> DomainJournalEntryLines => Set<JournalEntryLine>();
    public DbSet<FiscalCalendarPeriod> DomainFiscalPeriods => Set<FiscalCalendarPeriod>();
    public DbSet<PeriodCloseChecklistTask> DomainPeriodCloseTasks => Set<PeriodCloseChecklistTask>();

    public DbSet<CostCenter> DomainCostCenters => Set<CostCenter>();
    public DbSet<CostCenterBudget> DomainCostCenterBudgets => Set<CostCenterBudget>();

    public DbSet<WorkCenterMaster> DomainWorkCenters => Set<WorkCenterMaster>();
    public DbSet<BillOfMaterialHeader> DomainBoms => Set<BillOfMaterialHeader>();
    public DbSet<BillOfMaterialComponent> DomainBomComponents => Set<BillOfMaterialComponent>();
    public DbSet<ManufacturingRouting> DomainRoutings => Set<ManufacturingRouting>();
    public DbSet<RoutingOperationStep> DomainRoutingOperations => Set<RoutingOperationStep>();
    public DbSet<PlannedOrder> DomainPlannedOrders => Set<PlannedOrder>();

    // Enterprise readiness wave (068-071)
    public DbSet<ConditionTypeEntity> ConditionTypes => Set<ConditionTypeEntity>();
    public DbSet<AccessSequenceEntity> AccessSequences => Set<AccessSequenceEntity>();
    public DbSet<AccessStepEntity> AccessSteps => Set<AccessStepEntity>();
    public DbSet<ConditionRecordEntity> ConditionRecords => Set<ConditionRecordEntity>();
    public DbSet<ConditionScaleEntity> ConditionScales => Set<ConditionScaleEntity>();
    public DbSet<PriceRequestEntity> PriceRequests => Set<PriceRequestEntity>();
    public DbSet<PriceTraceEntity> PriceTraces => Set<PriceTraceEntity>();
    public DbSet<RebateAccrualEntity> RebateAccruals => Set<RebateAccrualEntity>();
    public DbSet<CostEstimateEntity> CostEstimates => Set<CostEstimateEntity>();
    public DbSet<CostComponentEntity> CostComponents => Set<CostComponentEntity>();
    public DbSet<CostActivityRateEntity> CostActivityRates => Set<CostActivityRateEntity>();
    public DbSet<CostSettlementEntity> CostSettlements => Set<CostSettlementEntity>();
    public DbSet<CostVarianceEntity> CostVariances => Set<CostVarianceEntity>();
    public DbSet<WipBalanceEntity> WipBalances => Set<WipBalanceEntity>();
    public DbSet<CountryRuleSetEntity> CountryRuleSets => Set<CountryRuleSetEntity>();
    public DbSet<PayrollRunEntity> PayrollRuns => Set<PayrollRunEntity>();
    public DbSet<PayrollRunLineEntity> PayrollRunLines => Set<PayrollRunLineEntity>();
    public DbSet<EosbAccrualEntity> EosbAccruals => Set<EosbAccrualEntity>();
    public DbSet<WpsBatchEntity> WpsBatches => Set<WpsBatchEntity>();
    public DbSet<PayrollTaxRuleEntity> PayrollTaxRules => Set<PayrollTaxRuleEntity>();
    public DbSet<EInvoiceSubmissionEntity> EInvoiceSubmissions => Set<EInvoiceSubmissionEntity>();
    public DbSet<PermissionEntity> PermissionEntities => Set<PermissionEntity>();
    public DbSet<RolePermissionEntity> RolePermissionEntities => Set<RolePermissionEntity>();
    public DbSet<OrgAssignmentEntity> OrgAssignments => Set<OrgAssignmentEntity>();
    public DbSet<PolicyRuleEntity> PolicyRules => Set<PolicyRuleEntity>();
    public DbSet<FieldPolicyEntity> FieldPolicies => Set<FieldPolicyEntity>();
    public DbSet<StepUpChallengeEntity> StepUpChallenges => Set<StepUpChallengeEntity>();
    public DbSet<ScimResourceEntity> ScimResources => Set<ScimResourceEntity>();

    // Multi-Portal Suite: iam_grc (SAP GRC / Cloud IAG)
    public DbSet<GrcAccessRequestEntity> GrcAccessRequests => Set<GrcAccessRequestEntity>();
    public DbSet<GrcAccessRequestStageEntity> GrcAccessRequestStages => Set<GrcAccessRequestStageEntity>();
    public DbSet<GrcSodRuleEntity> GrcSodRules => Set<GrcSodRuleEntity>();
    public DbSet<GrcMitigatingControlEntity> GrcMitigatingControls => Set<GrcMitigatingControlEntity>();
    public DbSet<GrcBusinessRoleEntity> GrcBusinessRoles => Set<GrcBusinessRoleEntity>();
    public DbSet<GrcUarCampaignEntity> GrcUarCampaigns => Set<GrcUarCampaignEntity>();
    public DbSet<GrcUarReviewItemEntity> GrcUarReviewItems => Set<GrcUarReviewItemEntity>();
    public DbSet<GrcFirefighterLogReviewEntity> GrcFirefighterLogReviews => Set<GrcFirefighterLogReviewEntity>();
    public DbSet<GrcAuditLogEntity> GrcAuditLogs => Set<GrcAuditLogEntity>();

    // Multi-Portal Suite: hcm_sf (SAP SuccessFactors)
    public DbSet<SfEmployeeProfileEntity> SfEmployeeProfiles => Set<SfEmployeeProfileEntity>();
    public DbSet<SfRbpRuleEntity> SfRbpRules => Set<SfRbpRuleEntity>();
    public DbSet<SfGoalEntity> SfGoals => Set<SfGoalEntity>();
    public DbSet<SfPerformanceReviewEntity> SfPerformanceReviews => Set<SfPerformanceReviewEntity>();
    public DbSet<SfDevelopmentPlanEntity> SfDevelopmentPlans => Set<SfDevelopmentPlanEntity>();
    public DbSet<SfLmsCourseEntity> SfLmsCourses => Set<SfLmsCourseEntity>();
    public DbSet<SfLmsCompletionEntity> SfLmsCompletions => Set<SfLmsCompletionEntity>();
    public DbSet<SfSuccessionPlanEntity> SfSuccessionPlans => Set<SfSuccessionPlanEntity>();
    public DbSet<SfBusinessRuleEntity> SfBusinessRules => Set<SfBusinessRuleEntity>();
    public DbSet<SfAuditLogEntity> SfAuditLogs => Set<SfAuditLogEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureEntities(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(YuktiraDbContext).Assembly);
        modelBuilder.ApplyPhase3Configurations();
        modelBuilder.ApplyPhase4Configurations();
        modelBuilder.ApplyEnterpriseReadinessConfigurations();
        modelBuilder.ApplyWave2DepthConfigurations();
        modelBuilder.ConfigureMultiPortalEntities();
        ApplyLegacyInsertDefaults(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }

    /// <summary>
    /// Legacy SQL seed scripts insert into EF-owned tables without every column.
    /// Non-nullable columns get a safe database default so those inserts keep
    /// working; the application always writes real values through EF.
    /// </summary>
    private static void ApplyLegacyInsertDefaults(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var hasDefault =
                    property.FindAnnotation(Microsoft.EntityFrameworkCore.Metadata.RelationalAnnotationNames.DefaultValue) != null ||
                    property.FindAnnotation(Microsoft.EntityFrameworkCore.Metadata.RelationalAnnotationNames.DefaultValueSql) != null;
                if (property.IsPrimaryKey() || hasDefault)
                    continue;
                if (property.ValueGenerated != Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never)
                    continue;
                if (property.IsNullable)
                    continue;

                var type = property.ClrType;
                if (type == typeof(string)) property.SetDefaultValue("");
                else if (type == typeof(decimal)) property.SetDefaultValueSql("0");
                else if (type == typeof(int)) property.SetDefaultValueSql("0");
                else if (type == typeof(long)) property.SetDefaultValueSql("0");
                else if (type == typeof(bool)) property.SetDefaultValueSql("false");
                else if (type == typeof(DateTime)) property.SetDefaultValueSql("CURRENT_TIMESTAMP");
                else if (type == typeof(Guid)) property.SetDefaultValueSql("'00000000-0000-0000-0000-000000000000'");
            }
        }
    }

    private void ConfigureEntities(ModelBuilder mb)
    {
        foreach (var type in typeof(EntityBase).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && t.BaseType == typeof(EntityBase)))
        {
            var entity = mb.Entity(type);
            entity.HasKey(nameof(EntityBase.Id));
            entity.Property(nameof(EntityBase.CreatedAt)).HasDefaultValueSql("CURRENT_TIMESTAMP");

            var tenantProp = type.GetProperty("TenantId");
            if (tenantProp != null && tenantProp.PropertyType == typeof(Guid))
            {
                entity.HasQueryFilter(BuildTenantFilter(type));
            }
        }
    }

    private LambdaExpression BuildTenantFilter(Type entityType)
    {
        var param = Expression.Parameter(entityType, "e");
        var tenantProp = Expression.Convert(Expression.Property(param, "TenantId"), typeof(Guid?));
        var ctxExpr = Expression.Constant(this);
        var effectiveProp = Expression.Property(ctxExpr, nameof(EffectiveTenantId));
        var isNull = Expression.Equal(effectiveProp, Expression.Constant(null, typeof(Guid?)));
        var eq = Expression.Equal(tenantProp, effectiveProp);

        // In production every context is created by DI with an ITenantContext.
        // There the filter fails closed: no resolved tenant → no rows.
        // Contexts built without a tenant context (tests, migrations, system
        // operations) keep the compatibility behaviour: unscoped reads all,
        // scoped reads only the matching tenant.
        var body = _tenantContext != null
            ? (Expression)Expression.AndAlso(Expression.Not(isNull), eq)
            : Expression.OrElse(isNull, eq);

        return Expression.Lambda(body, param);
    }

    public override int SaveChanges() { ApplyAudit(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { ApplyAudit(); return base.SaveChangesAsync(ct); }

    private void ApplyAudit()
    {
        var effectiveTid = EffectiveTenantId;
        foreach (var entry in ChangeTracker.Entries<EntityBase>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = DateTime.UtcNow;
                if (effectiveTid.HasValue)
                {
                    var tenantProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "TenantId");
                    if (tenantProp != null && tenantProp.CurrentValue is Guid g && g == Guid.Empty)
                        tenantProp.CurrentValue = effectiveTid.Value;
                }
            }
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = DateTime.UtcNow;
                entry.Property(nameof(EntityBase.CreatedAt)).IsModified = false;

                var versionProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Version");
                if (versionProp != null && versionProp.CurrentValue is int ver)
                    versionProp.CurrentValue = ver + 1;
            }
        }
    }
}
