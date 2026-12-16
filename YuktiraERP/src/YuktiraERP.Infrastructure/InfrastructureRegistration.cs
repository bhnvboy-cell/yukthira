using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Messaging;
using YuktiraERP.Infrastructure.MultiTenant;
using YuktiraERP.Infrastructure.Security;
using YuktiraERP.Infrastructure.Services;
using YuktiraERP.Infrastructure.Hubs;
using YuktiraERP.Infrastructure.Services.Connectors;
using YuktiraERP.Infrastructure.Caching;
using YuktiraERP.Infrastructure.BackgroundServices;
using YuktiraERP.Infrastructure.Telemetry;
using YuktiraERP.PluginSdk;

namespace YuktiraERP.Infrastructure;

public static class InfrastructureRegistration
{
    public static IServiceCollection AddYuktiraInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("YuktiraDb");
        var rlsEnabled = configuration.GetValue<bool>("Database:RlsEnabled");
        services.AddScoped<TenantSaveChangesInterceptor>();
        services.AddScoped<TenantRlsInterceptor>();
        if (!string.IsNullOrEmpty(connStr))
        {
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
            services.AddDbContext<YuktiraDbContext>((sp, options) =>
            {
                var builder = options
                    .UseNpgsql(connStr)
                    .AddInterceptors(sp.GetRequiredService<TenantSaveChangesInterceptor>());
                if (rlsEnabled)
                    builder.AddInterceptors(sp.GetRequiredService<TenantRlsInterceptor>());
            });
        }
        else
        {
            services.AddDbContext<YuktiraDbContext>((sp, options) => options
                .UseInMemoryDatabase("YuktiraERP")
                .AddInterceptors(sp.GetRequiredService<TenantSaveChangesInterceptor>()));
        }

        services.AddScoped<ISqlMigrationRunner, SqlMigrationRunner>();
        services.AddMemoryCache();
        services.AddHttpClient();
        services.AddHttpContextAccessor();

        services.AddSingleton<IMessageBus, InMemoryMessageBus>();
        services.AddHostedService<MessageBusConsumerService>();
        services.AddHostedService<IntegrationQueueBackgroundService>();
        services.AddHostedService<MrpSchedulerBackgroundService>();

        services.AddSingleton<IKeyProvider>(sp => new ConfigurableKeyProvider(configuration));
        services.AddSingleton<IEncryptionService>(sp => new AesEncryptionService(sp.GetRequiredService<IKeyProvider>()));
        services.AddSingleton<IKekProvider>(sp =>
        {
            var vaultUrl = configuration["Encryption:Vault:BaseUrl"];
            var vaultToken = configuration["Encryption:Vault:Token"] ?? Environment.GetEnvironmentVariable("VAULT_TOKEN");
            var vaultKey = configuration["Encryption:Vault:TransitKeyName"] ?? "yuktira-kek";
            var vaultMount = configuration["Encryption:Vault:MountPath"] ?? "transit";
            if (!string.IsNullOrWhiteSpace(vaultUrl) && !string.IsNullOrWhiteSpace(vaultToken))
            {
                var factory = sp.GetRequiredService<IHttpClientFactory>();
                return new HashiCorpVaultTransitKekProvider(factory.CreateClient("VaultTransit"), vaultUrl, vaultToken, vaultKey, vaultMount);
            }
            return new LocalAesGcmKekProvider(sp.GetRequiredService<IKeyProvider>());
        });
        services.AddSingleton<IDataProtectionService, EnvelopeDataProtectionService>();
        services.AddSingleton<IFederationProvider, FederationValidationService>();
        services.AddScoped<IDataRetentionService, DataRetentionService>();
        services.AddScoped<IMfaHardeningService, MfaHardeningService>();
        services.AddScoped<IOrgAuthorizationService, OrgAuthorizationService>();
        services.AddScoped<IPhase4FinanceService, Phase4FinanceService>();
        services.AddScoped<IPhase5CommercialService, Phase5CommercialService>();
        services.AddScoped<IPhase6MfgLogisticsService, Phase6MfgLogisticsService>();
        services.AddSingleton<IPayrollCountryPack, IndiaPayrollCountryPack>();
        services.AddSingleton<IPayrollCountryPack, KsaPayrollCountryPack>();
        services.AddSingleton<IPayrollCountryPack, GenericPayrollCountryPack>();
        services.AddScoped<IPhase7HrCrmAnalyticsService, Phase7HrCrmAnalyticsService>();
        services.AddScoped<IPhase8PlatformService, Phase8PlatformService>();

        // Enterprise readiness wave (068-071)
        services.AddScoped<IConditionPricingService, ConditionPricingService>();
        services.AddScoped<ICostingCloseService, CostingCloseService>();
        services.AddScoped<IPayrollRuleSetService, PayrollRuleSetService>();

        // ZATCA Phase 2: envelope stamp + pluggable clearance client.
        var zatcaStampKey = configuration["Zatca:StampKey"];
        if (string.IsNullOrWhiteSpace(zatcaStampKey)) zatcaStampKey = configuration["Encryption:Key"];
        if (string.IsNullOrWhiteSpace(zatcaStampKey)) zatcaStampKey = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(zatcaStampKey))
            zatcaStampKey = "YuktiraERP-DevFallback-Zatca-Stamp-Key-Change-Before-Production-2026!";
        services.AddSingleton<IZatcaCryptoStamp>(
            new HmacZatcaCryptoStamp(zatcaStampKey, configuration["Zatca:KeyId"]));
        var zatcaBaseUrl = configuration["Zatca:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(zatcaBaseUrl))
        {
            var zatcaTimeout = int.TryParse(configuration["Zatca:TimeoutSeconds"], out var parsedTimeout)
                ? parsedTimeout
                : 30;
            services.AddHttpClient<IZatcaClearanceClient, HttpZatcaClearanceClient>(http =>
            {
                http.BaseAddress = new Uri(zatcaBaseUrl);
                http.Timeout = TimeSpan.FromSeconds(Math.Max(1, zatcaTimeout));
            });
        }
        else
        {
            services.AddScoped<IZatcaClearanceClient, SimulatedZatcaClearanceClient>();
        }
        services.AddScoped<IEInvoiceSubmissionService, EInvoiceSubmissionService>();
        services.AddScoped<EnterpriseIdentityService>();
        services.AddScoped<IEnterpriseAuthorizationService>(sp => sp.GetRequiredService<EnterpriseIdentityService>());
        services.AddScoped<IFieldPolicy>(sp => sp.GetRequiredService<EnterpriseIdentityService>());
        services.AddScoped<IStepUpChallengeService>(sp => sp.GetRequiredService<EnterpriseIdentityService>());
        services.AddScoped<IScimProvisioner, ScimProvisioner>();

        // Distributed Caching - Try Redis first, fall back to in-memory
        services.Configure<RedisCacheOptions>(configuration.GetSection("Redis"));
        var redisConnection = configuration["Redis:Connection"];
        if (!string.IsNullOrEmpty(redisConnection))
        {
            try
            {
                var opts = StackExchange.Redis.ConfigurationOptions.Parse(redisConnection);
                opts.AbortOnConnectFail = false;
                var conn = StackExchange.Redis.ConnectionMultiplexer.Connect(opts);
                if (conn.IsConnected)
                {
                    services.AddSingleton<IDistributedCacheService, RedisCacheService>();
                }
                else
                {
                    services.AddSingleton<IDistributedCacheService, MemoryCacheFallbackService>();
                }
                conn.Dispose();
            }
            catch
            {
                services.AddSingleton<IDistributedCacheService, MemoryCacheFallbackService>();
            }
        }
        else
        {
            services.AddSingleton<IDistributedCacheService, MemoryCacheFallbackService>();
        }

        services.AddSingleton<IModuleCatalog, ModuleCatalog>();

        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<YuktiraERP.Infrastructure.Caching.IMasterDataCacheService, YuktiraERP.Infrastructure.Caching.MasterDataCacheService>();
        services.AddScoped<YuktiraERP.Infrastructure.Caching.IFieldPolicyCacheService, YuktiraERP.Infrastructure.Caching.FieldPolicyCacheService>();
        services.AddScoped<ITenantResolver, TenantResolver>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<ISmsSender, TwilioSmsSender>();
        services.AddScoped<INumberRangeService, NumberRangeService>();
services.AddScoped<IAccountDeterminationService, AccountDeterminationService>();
services.AddScoped<IDocumentLockService, DocumentLockService>();
        services.AddScoped<IUserPositionService, UserPositionService>();
        services.AddScoped<IFirefighterAccessService, FirefighterAccessService>();

        // Multi-Portal Suite: SAP IAS/IPS, SAP GRC/IAG (iam_grc), SAP SuccessFactors (hcm_sf)
        services.Configure<YuktiraERP.Core.MultiPortal.PortalOptions>(configuration.GetSection(YuktiraERP.Core.MultiPortal.PortalOptions.SectionName));
        services.AddScoped<YuktiraERP.Core.MultiPortal.IIdentityProvisioningService, YuktiraERP.Infrastructure.MultiPortal.IdentityProvisioningService>();
        services.AddScoped<IOutboxEventAdapter, YuktiraERP.Infrastructure.MultiPortal.HrLifecycleOutboxAdapter>();
        services.AddScoped<YuktiraERP.Core.MultiPortal.IGrcGovernanceService, YuktiraERP.Infrastructure.MultiPortal.GrcGovernanceService>();
        services.AddScoped<YuktiraERP.Core.MultiPortal.ISfBusinessRuleEngine, YuktiraERP.Infrastructure.MultiPortal.SfBusinessRuleEngine>();
        services.AddScoped<YuktiraERP.Core.MultiPortal.ISuccessFactorsService, YuktiraERP.Infrastructure.MultiPortal.SuccessFactorsService>();
        services.AddHostedService<YuktiraERP.Infrastructure.MultiPortal.GovernanceBackgroundWorker>();
services.AddScoped<IStockLedgerService, StockLedgerService>();
services.AddScoped<IStockMigrationService, StockMigrationService>();
services.AddScoped<ISchemaReconciler, SchemaReconciler>();
services.AddScoped<IBusinessPartnerService, BusinessPartnerService>();
services.AddScoped<IStatusManagementService, StatusManagementService>();
services.AddScoped<IExceptionWorklistService, ExceptionWorklistService>();
services.AddScoped<IAutomationRuleService, AutomationRuleService>();
services.AddScoped<IJobSchedulerService, JobSchedulerService>();
services.AddScoped<IElectronicSignatureService, ElectronicSignatureService>();
services.AddScoped<IProcureToPaySliceService, ProcureToPaySliceService>();
services.AddScoped<ITCodeConformanceService, TCodeConformanceService>();
services.AddSingleton<ButtonRegistrationStore>();
services.AddScoped<IDocumentFlowQueryService, DocumentFlowQueryService>();
services.AddScoped<IDocumentHistoryService, DocumentHistoryService>();
services.AddScoped<IDraftService, DraftService>();
services.AddScoped<IValueHelpService, ValueHelpService>();
services.AddScoped<IDefaultsService, DefaultsService>();
services.AddScoped<IFieldControlService, FieldControlService>();
services.AddScoped<ICreateWithReferenceService, CreateWithReferenceService>();
services.AddScoped<ISelectionVariantService, SelectionVariantService>();
services.AddScoped<IWorklistService, WorklistService>();
services.AddScoped<ICommandPaletteService, CommandPaletteService>();
services.AddScoped<IBatchDeterminationService, BatchDeterminationService>();
services.AddScoped<IDuplicateDetectionService, DuplicateDetectionService>();
services.AddScoped<ISuggestionService, SuggestionService>();
services.AddScoped<IMassChangeService, MassChangeService>();
services.AddScoped<IOfflineReplayService, OfflineReplayService>();
services.AddScoped<IOcrToDraftService, OcrToDraftService>();
services.AddScoped<IProductionConfirmationService, ProductionConfirmationService>();
services.AddScoped<IExcelPasteService, ExcelPasteService>();
services.AddScoped<IOutputDeterminationService, OutputDeterminationService>();
services.AddScoped<INaturalLanguageEntryService, NaturalLanguageEntryService>();
services.AddScoped<IPaymentProposalService, PaymentProposalService>();
services.AddScoped<IGridQueryService, GridQueryService>();
services.AddScoped<IBarcodeParserService, BarcodeParserService>();
services.AddScoped<IMigrationCockpitService, MigrationCockpitService>();
services.AddScoped<ISetupWizardService, SetupWizardService>();
services.AddScoped<IAnalyticsService, AnalyticsService>();
services.AddScoped<ICustomFieldService, CustomFieldService>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IApprovalDelegationService, ApprovalDelegationService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IPluginService, PluginService>();
        services.AddSingleton<PluginLoader>();
        services.AddScoped<ICustomizationService, CustomizationService>();
        services.AddScoped<IIntegrationHub, IntegrationHubService>();
        services.AddScoped<IIntegrationQueueService, IntegrationQueueService>();
        services.AddScoped<IWebhookService, WebhookService>();
        services.AddScoped<IDataSyncService, DataSyncService>();
        services.AddSingleton<ConnectorRegistry>(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient();
            var reg = new ConnectorRegistry();
            reg.Register(new SapS4HanaConnector(http));
            reg.Register(new SapHanaConnector(http));
            reg.Register(new OracleErpConnector(http));
            reg.Register(new MesConnector(http));
            reg.Register(new LimsConnector(http));
            return reg;
        });
        services.AddScoped<IEdiService, EdiService>();
        services.AddScoped<IFxValuationService, FxValuationService>();
        services.AddScoped<IFinancialAnomalyService, FinancialAnomalyService>();
        services.AddScoped<IKpiService, KpiService>();
        services.AddScoped<ILiveUpdateService, LiveUpdateService>();
        services.AddScoped<IMrpService, MrpService>();
        services.AddScoped<ICapacityPlanningService, CapacityPlanningService>();
        services.AddScoped<IPredictabilityService, PredictabilityService>();
        services.AddScoped<IAccountingService, AccountingService>();
        services.AddScoped<ITaxService, TaxService>();
        services.AddScoped<ICurrencyService, CurrencyService>();
        services.AddScoped<ICostAllocationService, CostAllocationService>();
        services.AddScoped<ILocalizationService, LocalizationService>();
        services.AddScoped<IPayrollService, PayrollService>();
        services.AddScoped<ITransactionCodeService, TransactionCodeService>();
        services.AddScoped<ISecurityImportService, SecurityImportService>();
        services.AddScoped<IWorkflowEngine, WorkflowService>();
        services.AddScoped<ISuperUserService, SuperUserService>();
        services.AddScoped<IThemeService, ThemeService>();
        services.AddScoped<ITCodeGeneratorService, TCodeGeneratorService>();
        services.AddScoped<ITCodeCustomizationService, TCodeCustomizationService>();
        services.AddScoped<IBatchService, BatchService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IStockOverviewService, StockOverviewService>();
        services.AddScoped<IGoodsMovementService, GoodsMovementService>();
        services.AddScoped<YuktiraERP.Core.Interfaces.IMovementTypeEngineService, MovementTypeEngineService>();
        services.AddScoped<YuktiraERP.Infrastructure.Services.IMovementTypeEngineService, MovementTypeEngineService>();
        services.AddScoped<IProductionOrderService, ProductionOrderService>();
        services.AddScoped<IBankService, BankService>();
        services.AddScoped<IDepartmentKeyService, DepartmentKeyService>();
        services.AddScoped<IReleaseStrategyService, ReleaseStrategyService>();
        services.AddScoped<IPrPoConversionService, PrPoConversionService>();
        services.AddScoped<IApprovalWorkflowService, ApprovalWorkflowService>();
        services.AddScoped<IThreeWayMatchService, ThreeWayMatchService>();
        services.AddScoped<YuktiraERP.Infrastructure.Services.IQualityNotificationService, QualityNotificationService>();
        services.AddScoped<YuktiraERP.Infrastructure.Services.IInspectionResultService, InspectionResultService>();
        services.AddScoped<IQMMasterDataService, QMMasterDataService>();
        services.AddScoped<IQMInspectionConfigService, QMInspectionConfigService>();
        services.AddScoped<IQualityManagementService, QualityManagementService>();
        services.AddScoped<ICustomerComplaintReturnService, CustomerComplaintReturnService>();
        services.AddScoped<ISoxComplianceService, SoxComplianceService>();
        services.AddScoped<IAuthorizationTraceService, AuthorizationTraceService>();
        services.AddScoped<IUniversalJournalService, UniversalJournalService>();
        services.AddScoped<IRFWarehouseService, RFWarehouseService>();
        services.AddScoped<IWavePickService, WavePickService>();
        services.AddScoped<IVelocitySlottingService, VelocitySlottingService>();
        services.AddScoped<IFiniteCapacityScheduler, FiniteCapacityScheduler>();
        services.AddScoped<IMrpEventScheduler, MrpEventScheduler>();
        services.AddScoped<IConsolidationService, ConsolidationService>();
        services.AddScoped<ILocalizationTaxService, LocalizationTaxService>();
        services.AddScoped<IAiDocumentOcrService, AiDocumentOcrService>();
        services.AddScoped<IAiPredictiveService, AiPredictiveService>();
        services.AddScoped<IPricingEngineService, PricingEngineService>();
        services.AddScoped<ISalesBillingService, SalesBillingService>();
        services.AddScoped<IPipelineDiagnosticService, PipelineDiagnosticService>();
        services.AddScoped<IInventoryMovementService, InventoryMovementService>();
        services.AddScoped<IStockReservationService, StockReservationService>();
        services.AddScoped<IInventoryReportingService, InventoryReportingService>();
        services.AddScoped<IInventoryValuationService, InventoryValuationService>();
        services.AddScoped<IUomConversionService, UomConversionService>();
        services.AddSingleton<ITCodeLayoutRegistry, TCodeLayoutRegistry>();
        services.AddScoped<ITransactionSequenceService, TransactionSequenceService>();
        services.AddScoped<CacheService>();
        services.AddHostedService<IntegrationQueueBackgroundService>();
        services.AddHostedService<MrpSchedulerBackgroundService>();

        services.AddScoped<IZqmAutoLotGeneratorService, ZqmAutoLotGeneratorService>();
        services.AddScoped<IZqmResultsWorkbenchService, ZqmResultsWorkbenchService>();
        services.AddScoped<IZqmUsageDecisionEngineService, ZqmUsageDecisionEngineService>();
        services.AddScoped<IZqmUdReversalEngineService, ZqmUdReversalEngineService>();
        services.AddScoped<IZqmHandlingUnitService, ZqmHandlingUnitService>();
        services.AddScoped<IZqmQaWorklistService, ZqmQaWorklistService>();
        services.AddScoped<IZqmNonConformanceService, ZqmNonConformanceService>();
        services.AddScoped<IZqmLabCalculatorService, ZqmLabCalculatorService>();
        services.AddScoped<IZqmCoaGeneratorService, ZqmCoaGeneratorService>();
        services.AddScoped<IZqmPipelineDiagnosticService, ZqmPipelineDiagnosticService>();

        // QM Inspection Plan & Auto-Generation Engine
        services.AddScoped<IInspectionPlanService, InspectionPlanService>();
        services.AddScoped<IAutoInspectionPlanGenerator, AutoInspectionPlanGenerator>();
        services.AddScoped<IMicService, MicService>();

        // QM depth: QA32 worklist, QE51N results, QA11 usage decision + cross-module flows.
        services.AddScoped<IQmLotCreationService, QmLotCreationService>();
        services.AddScoped<IMmStockCommandService, MmStockCommandService>();
        services.AddScoped<IFiPostingService, FiQualityPostingService>();
        services.AddScoped<IPpQualityHoldService, PpQualityHoldService>();
        services.AddScoped<IPmCalibrationContract, PmCalibrationContract>();
        services.AddScoped<IQmVendorRatingContract, QmVendorRatingService>();
        services.AddScoped<QmDepthService>();
        services.AddScoped<IQmDepthService>(sp => sp.GetRequiredService<QmDepthService>());
        services.AddScoped<IQmQueryService>(sp => sp.GetRequiredService<QmDepthService>());

        // Transactional outbox + in-process event bus used by the QM integration handlers.
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddScoped<GoodsReceiptInspectionRequestedHandler>();
        services.AddScoped<ProductionOrderReleasedHandler>();
        services.AddScoped<ProductionOutputInspectionRequestedHandler>();
        services.AddScoped<OutboundDeliveryInspectionRequestedHandler>();
        services.AddScoped<UsageDecisionPostedMmHandler>();
        services.AddScoped<UsageDecisionPostedFiHandler>();
        services.AddScoped<QualityDefectDetectedPpHandler>();
        services.AddSingleton<IEventSubscriptionCatalog>(_ =>
        {
            var catalog = new EventSubscriptionCatalog();
            catalog.Subscribe<GoodsReceiptInspectionRequestedEvent, GoodsReceiptInspectionRequestedHandler>();
            catalog.Subscribe<ProductionOrderReleasedEvent, ProductionOrderReleasedHandler>();
            catalog.Subscribe<ProductionOutputInspectionRequestedEvent, ProductionOutputInspectionRequestedHandler>();
            catalog.Subscribe<OutboundDeliveryInspectionRequestedEvent, OutboundDeliveryInspectionRequestedHandler>();
            catalog.Subscribe<UsageDecisionPostedEvent, UsageDecisionPostedMmHandler>();
            catalog.Subscribe<UsageDecisionPostedEvent, UsageDecisionPostedFiHandler>();
            catalog.Subscribe<QualityDefectDetectedEvent, QualityDefectDetectedPpHandler>();
            return catalog;
        });
        services.AddScoped<IEventBusRegistry>(sp => new EventBusRegistry(
            sp,
            sp.GetService<ILogger<EventBusRegistry>>(),
            sp.GetService<IEventSubscriptionCatalog>()));
        services.AddHostedService<OutboxBackgroundProcessor>();

        // D-004: secondary mechanisms subscribe to the canonical outbox.
        services.AddScoped<IOutboxEventAdapter, Messaging.Adapters.IntegrationQueueOutboxAdapter>();
        services.AddScoped<IOutboxEventAdapter, Messaging.Adapters.FinancialEventOutboxAdapter>();
        services.AddScoped<IOutboxEventAdapter, Messaging.Adapters.MesErpOutboxAdapter>();

        // V2.0: ML.NET QC Engine
        services.AddScoped<IQualityVisionInspectionEngine, QualityVisionInspectionEngine>();
        services.AddScoped<INaturalLanguageQueryEngine, NaturalLanguageQueryEngine>();

        // V2.0: Mobile Offline Sync & Notifications
        services.AddScoped<IOfflineQueueService, OfflineQueueService>();
        services.AddScoped<IMobileNotificationService, MobileNotificationService>();

        // V2.0: EDI B2B Transport
        services.AddScoped<IEdiAs2Handler, EdiAs2Handler>();
        services.AddScoped<IEdiTransactionProcessor, EdiTransactionProcessor>();

        // V2.0: CQRS Event Sourcing
        services.AddScoped<IEventStoreService, EventStoreService>();
        services.AddScoped<IEventProjectionService, EventProjectionService>();

        // Module Data Sync: Template generation, validation, bulk upload
        services.AddScoped<IModuleDataSyncService, ModuleDataSyncService>();
        services.AddSingleton<ISyncSessionStore, SyncSessionStore>();

        // Enhanced Template Generator & Data Sync V2
        services.AddScoped<IModuleTemplateService, ModuleTemplateService>();

        // Module Gap: SD
        services.AddScoped<ICreditManagementService, CreditManagementService>();
        services.AddScoped<ISchedulingAgreementService, SchedulingAgreementService>();
        services.AddScoped<IRevenueRecognitionService, RevenueRecognitionService>();
        // Module Gap: WM
        services.AddScoped<IPutawayStrategyService, PutawayStrategyService>();
        services.AddScoped<ICrossDockService, CrossDockService>();
        // Module Gap: FI
        services.AddScoped<IIntercompanyAccountingService, IntercompanyAccountingService>();
        services.AddScoped<IWithholdingTaxService, WithholdingTaxService>();
        services.AddScoped<IFinancialCloseService, FinancialCloseService>();
        // Module Gap: CO
        services.AddScoped<IProductCostingService, ProductCostingService>();
        services.AddScoped<IProfitabilityAnalysisService, ProfitabilityAnalysisService>();
        services.AddScoped<ITransferPricingService, TransferPricingService>();
        // Module Gap: HR
        services.AddScoped<IBenefitsService, BenefitsService>();
        services.AddScoped<ISuccessionPlanningService, SuccessionPlanningService>();
        // MDG
        services.AddScoped<IMdgService, MdgService>();
        // SPC
        services.AddScoped<ISpcEngineService, SpcEngineService>();
        // DDMRP Demand-Driven MRP Buffer Engine
        services.AddScoped<IDdmrpBufferService, DdmrpBufferService>();

        // Exchange Rate Sync (background job + providers + status store)
        services.Configure<ExchangeRateSyncOptions>(configuration.GetSection(ExchangeRateSyncOptions.SectionName));
        services.AddHttpClient("fx", client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<IExchangeRateSyncStatusStore, ExchangeRateSyncStatusStore>();
        services.AddSingleton<IExchangeRateProvider, EcbExchangeRateProvider>();
        services.AddSingleton<IExchangeRateProvider, OpenExchangeRatesProvider>();
        services.AddScoped<IExchangeRateSyncService, ExchangeRateSyncService>();
        services.AddHostedService<ExchangeRateSyncJob>();

        services.Configure<SelfHealingOptions>(configuration.GetSection(SelfHealingOptions.SectionName));
        services.Configure<Nl2SqlOptions>(configuration.GetSection(Nl2SqlOptions.SectionName));
        services.Configure<VisionQmOptions>(configuration.GetSection(VisionQmOptions.SectionName));
        services.Configure<FinancialEventStreamOptions>(configuration.GetSection(FinancialEventStreamOptions.SectionName));
        services.Configure<MrpEngineOptions>(configuration.GetSection(MrpEngineOptions.SectionName));
        services.Configure<ColumnarCacheOptions>(configuration.GetSection(ColumnarCacheOptions.SectionName));
        services.Configure<MassBalanceOptions>(configuration.GetSection(MassBalanceOptions.SectionName));
        services.Configure<EmissionsOptions>(configuration.GetSection(EmissionsOptions.SectionName));
        services.AddScoped<ISelfHealingReconciliationService, SelfHealingReconciliationService>();
        services.AddScoped<INl2SqlService, Nl2SqlService>();
        services.AddScoped<IVisionQmGateService, VisionQmGateService>();
        services.AddScoped<IWorkflowThresholdService, WorkflowThresholdService>();
        services.AddScoped<IMassBalanceCalculator, MassBalanceCalculator>();
        services.AddScoped<IEmissionsTrackerService, EmissionsTrackerService>();
        services.AddSingleton<IFinancialEventStream, FinancialEventStream>();
        services.AddSingleton<IColumnarJournalCache, ColumnarJournalCache>();
        services.AddSingleton<IDuckdbAnalyticsService, DuckdbAnalyticsService>();
        services.AddSingleton<EventDrivenMrpEngine>();
        services.AddSingleton<IMrpEventListener>(sp => sp.GetRequiredService<EventDrivenMrpEngine>());
        services.AddHostedService<SelfHealingReconciliationJob>();
        services.AddHostedService<FinancialEventStreamProcessor>();
        services.AddHostedService<ParquetExportWorker>();
        services.AddHostedService<MrpBusBridge>();

        var otlpEndpoint = configuration["Telemetry:Otlp:Endpoint"];
        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            services.AddHostedService(sp => new OtlpTraceExporter(
                otlpEndpoint,
                sp.GetRequiredService<ILogger<OtlpTraceExporter>>()));
        }

        RegisterRepositories(services);

        services.AddScoped<DataSeeder>();

        return services;
    }

    private static void RegisterRepositories(IServiceCollection services)
    {
        var entityTypes = typeof(EntityBase).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.BaseType == typeof(EntityBase));

        foreach (var entityType in entityTypes)
        {
            var repoInterface = typeof(IRepository<,>).MakeGenericType(entityType, typeof(Guid));
            var repoImpl = typeof(EfRepository<,>).MakeGenericType(entityType, typeof(Guid));
            services.AddScoped(repoInterface, repoImpl);
        }
    }
}
