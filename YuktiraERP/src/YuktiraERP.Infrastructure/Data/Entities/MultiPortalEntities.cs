namespace YuktiraERP.Infrastructure.Data.Entities;

// =============================================================================
// iam_grc Schema Entities (SAP GRC Access Control / Cloud IAG Equivalent)
// =============================================================================

public class GrcAccessRequestEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string RequestNumber { get; set; } = "";
    public string RequestType { get; set; } = "AssignRole"; // NewAccount, ChangeAccount, AssignRole, RemoveRole, ExtendValidity, Bulk
    public string RequesterUserId { get; set; } = "";
    public string TargetUserId { get; set; } = "";
    public string RequestedRolesJson { get; set; } = "[]";
    public string RequestedTCodesJson { get; set; } = "[]";
    public string Justification { get; set; } = "";
    public DateTime? ValidFromUtc { get; set; }
    public DateTime? ValidToUtc { get; set; }
    public string MsmpPath { get; set; } = "PathA_Standard"; // PathA_Standard, PathB_SodRisk, PathC_SensitiveBasis
    public string CurrentStage { get; set; } = "LineManager";
    public string? CurrentApproverUserId { get; set; }
    public string Status { get; set; } = "PendingApproval"; // PendingApproval, ReturnedForClarification, Approved, Provisioned, Rejected, Cancelled
    public string SodRiskLevel { get; set; } = "None"; // None, Low, Medium, High, Critical
    public string SodRiskSummaryJson { get; set; } = "[]";
    public string? MitigatingControlId { get; set; }
    public string QualificationStatus { get; set; } = "Compliant"; // Compliant, GracePeriodAllowed, BlockedByMissingCertification
    public DateTime? SlaDueAtUtc { get; set; }
    public int EscalationCount { get; set; }
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
}

public class GrcAccessRequestStageEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public Guid RequestId { get; set; }
    public int StageOrder { get; set; }
    public string StageName { get; set; } = "";
    public string? ApproverUserId { get; set; }
    public string? DelegatedFromUserId { get; set; }
    public string Decision { get; set; } = "Pending"; // Pending, Approved, Rejected, Returned, Forwarded, Escalated, Detoured, AutoProvisioned
    public string Comments { get; set; } = "";
    public string? MitigatingControlId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
}

public class GrcSodRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string RiskId { get; set; } = "";
    public string BusinessProcess { get; set; } = "";
    public string RiskName { get; set; } = "";
    public string Severity { get; set; } = "High"; // Critical, High, Medium, Low
    public string FunctionACode { get; set; } = "";
    public string FunctionATCodesCsv { get; set; } = "";
    public string FunctionBCode { get; set; } = "";
    public string FunctionBTCodesCsv { get; set; } = "";
    public string CrossSystemScope { get; set; } = "ERP";
    public bool IsActive { get; set; } = true;
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
}

public class GrcMitigatingControlEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string ControlCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    public int ReviewFrequencyDays { get; set; } = 90;
    public bool IsActive { get; set; } = true;
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class GrcBusinessRoleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string RoleCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string RoleType { get; set; } = "Business"; // Business, Composite, Single, Derived
    public string? ParentRoleCode { get; set; }
    public string? CompanyCode { get; set; }
    public string? PlantCode { get; set; }
    public string IncludedTCodesCsv { get; set; } = "";
    public string? AutoRuleDepartment { get; set; }
    public string? AutoRulePosition { get; set; }
    public string? AutoRuleLocation { get; set; }
    public string OwnerUserId { get; set; } = "admin";
    public bool IsSensitive { get; set; }
    public string RequiredCourseCodesCsv { get; set; } = "";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
}

public class GrcUarCampaignEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string CampaignCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string Cycle { get; set; } = "Quarterly"; // Quarterly, Annual
    public DateTime DueAtUtc { get; set; } = DateTime.UtcNow.AddDays(30);
    public string Status { get; set; } = "Open"; // Open, Completed, ExpiredAutoRevoked
    public string CreatedBy { get; set; } = "";
}

public class GrcUarReviewItemEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public Guid CampaignId { get; set; }
    public string TargetUserId { get; set; } = "";
    public string RoleCode { get; set; } = "";
    public string ReviewerUserId { get; set; } = "";
    public string Decision { get; set; } = "Pending"; // Pending, Keep, Revoke
    public DateTime? DecidedAtUtc { get; set; }
    public DateTime? DeprovisionedAtUtc { get; set; }
    public string Comments { get; set; } = "";
}

public class GrcFirefighterLogReviewEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public Guid FirefighterSessionId { get; set; }
    public string ControllerUserId { get; set; } = "";
    public string ExecutedTCodesJson { get; set; } = "[]";
    public string TableChangesJson { get; set; } = "[]";
    public string ReviewStatus { get; set; } = "PendingReview"; // PendingReview, Approved, Flagged
    public DateTime? ReviewedAtUtc { get; set; }
    public string Comments { get; set; } = "";
}

public class GrcAuditLogEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActorUserId { get; set; } = "";
    public string DetailsJson { get; set; } = "{}";
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}

// =============================================================================
// hcm_sf Schema Entities (SAP SuccessFactors Equivalent)
// =============================================================================

public class SfEmployeeProfileEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string EmployeeNumber { get; set; } = "";
    public string UserId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PositionCode { get; set; } = "";
    public string JobClassification { get; set; } = "";
    public string Department { get; set; } = "";
    public string OrgUnit { get; set; } = "";
    public string CostCenter { get; set; } = "";
    public string WorkLocation { get; set; } = "";
    public string? ManagerUserId { get; set; }
    public string? MatrixManagerUserId { get; set; }
    public string EmploymentStatus { get; set; } = "Active"; // Active, OnLeave, Suspended, Terminated
    public DateTime HireDateUtc { get; set; } = DateTime.UtcNow;
    public DateTime? TerminationDateUtc { get; set; }
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
}

public class SfRbpRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string PermissionGroupName { get; set; } = "";
    public string? DynamicDeptRule { get; set; }
    public string? DynamicJobRule { get; set; }
    public string? DynamicLocationRule { get; set; }
    public string PermissionRoleName { get; set; } = "";
    public string TargetPopulation { get; set; } = "DirectReports"; // Self, DirectReports, DirectReportsPlus2Levels, Department, All
    public string AllowedActionsCsv { get; set; } = "View";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class SfGoalEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string OwnerUserId { get; set; } = "";
    public Guid? ParentGoalId { get; set; }
    public string CascadeLevel { get; set; } = "Individual"; // Company, Department, Team, Individual
    public string Title { get; set; } = "";
    public string SmartDescription { get; set; } = "";
    public string MetricTarget { get; set; } = "";
    public decimal WeightagePercent { get; set; }
    public decimal ProgressPercent { get; set; }
    public string Status { get; set; } = "OnTrack"; // OnTrack, Behind, Completed, Draft
    public int CycleYear { get; set; } = DateTime.UtcNow.Year;
    public string MilestonesJson { get; set; } = "[]";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public int Version { get; set; } = 1;
}

public class SfPerformanceReviewEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string EmployeeUserId { get; set; } = "";
    public string ReviewCycle { get; set; } = "2026-Annual";
    public string TemplateName { get; set; } = "Standard 360 Review";
    public decimal SelfRating { get; set; }
    public decimal Peer360AvgRating { get; set; }
    public decimal ManagerRating { get; set; }
    public decimal GoalScore { get; set; }
    public decimal CompetencyScore { get; set; }
    public decimal WeightedFinalScore { get; set; }
    public string PotentialRating { get; set; } = "Medium"; // Low, Medium, High
    public int NineBoxCell { get; set; } = 5; // 1..9
    public string Status { get; set; } = "SelfEvaluation"; // SelfEvaluation, PeerFeedback, ManagerReview, Calibrated, Completed
    public string Comments { get; set; } = "";
    public int Version { get; set; } = 1;
}

public class SfDevelopmentPlanEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string EmployeeUserId { get; set; } = "";
    public string TargetPositionCode { get; set; } = "";
    public decimal ReadinessScorePercent { get; set; }
    public string CompetencyGapsJson { get; set; } = "[]";
    public string DevelopmentGoalsJson { get; set; } = "[]";
    public string? MentorUserId { get; set; }
    public string StretchAssignment { get; set; } = "";
    public string LinkedCourseCodesCsv { get; set; } = "";
    public string Status { get; set; } = "Active";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class SfLmsCourseEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string CourseCode { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "Compliance";
    public string MappedPositionCodesCsv { get; set; } = "";
    public string MappedRoleCodesCsv { get; set; } = "";
    public string MappedTCodesCsv { get; set; } = "";
    public string GateMode { get; set; } = "HardBlock"; // HardBlock, GracePeriodWarning, Optional
    public int ValidityDays { get; set; } = 365;
    public bool IsMandatory { get; set; } = true;
}

public class SfLmsCompletionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string UserId { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAtUtc { get; set; }
    public decimal ScorePercent { get; set; } = 100m;
    public string CertificateNumber { get; set; } = "";
    public string Status { get; set; } = "Completed"; // Completed, Expired, InProgress
}

public class SfSuccessionPlanEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string PositionCode { get; set; } = "";
    public string PositionTitle { get; set; } = "";
    public string? IncumbentUserId { get; set; }
    public string Criticality { get; set; } = "High"; // Critical, High, Medium
    public string FlightRisk { get; set; } = "Medium"; // High, Medium, Low
    public string SuccessorUserId { get; set; } = "";
    public string ReadinessHorizon { get; set; } = "OneToTwoYears"; // ReadyNow, OneToTwoYears, ThreeToFiveYears
    public string TalentPoolName { get; set; } = "Executive Bench";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class SfBusinessRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string RuleCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string TriggerEvent { get; set; } = "onSave"; // onInit, onChange, onSave, onPostSave
    public string ConditionExpression { get; set; } = "";
    public string ActionType { get; set; } = "";
    public string ActionPayloadJson { get; set; } = "{}";
    public bool IsActive { get; set; } = true;
}

public class SfAuditLogEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public bool IsDeleted { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActorUserId { get; set; } = "";
    public string DetailsJson { get; set; } = "{}";
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
