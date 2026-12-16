namespace YuktiraERP.Core.MultiPortal;

public record SodConflictDto(
    string RiskId,
    string RiskName,
    string BusinessProcess,
    string Severity,
    string FunctionACode,
    string[] MatchedFunctionATCodes,
    string FunctionBCode,
    string[] MatchedFunctionBTCodes);

public record SodSimulationResult(
    string HighestRiskLevel,
    IReadOnlyList<SodConflictDto> Conflicts);

public record QualificationCheckResult(
    string QualificationStatus, // Compliant, GracePeriodAllowed, BlockedByMissingCertification
    IReadOnlyList<string> MissingHardBlockCourses,
    IReadOnlyList<string> MissingGracePeriodCourses);

public record SubmitAccessRequestCommand(
    Guid TenantId,
    string RequestType,
    string RequesterUserId,
    string TargetUserId,
    string[] RequestedRoles,
    string[] RequestedTCodes,
    string Justification,
    DateTime? ValidFromUtc = null,
    DateTime? ValidToUtc = null,
    string? LineManagerUserId = null);

public record ApprovalDecisionCommand(
    Guid TenantId,
    Guid RequestId,
    string ActorUserId,
    string Decision, // Approve, Reject, ReturnForClarification, ForwardToDelegate
    string Comments = "",
    string? MitigatingControlId = null,
    string? ForwardToUserId = null);

public record AccessRequestStageDto(
    int StageOrder,
    string StageName,
    string? ApproverUserId,
    string? DelegatedFromUserId,
    string Decision,
    string Comments,
    string? MitigatingControlId,
    DateTime? DecidedAtUtc);

public record AccessRequestDetailDto(
    Guid Id,
    string RequestNumber,
    string RequestType,
    string RequesterUserId,
    string TargetUserId,
    string[] RequestedRoles,
    string[] RequestedTCodes,
    string MsmpPath,
    string CurrentStage,
    string? CurrentApproverUserId,
    string Status,
    string SodRiskLevel,
    IReadOnlyList<SodConflictDto> SodConflicts,
    string? MitigatingControlId,
    string QualificationStatus,
    DateTime? SlaDueAtUtc,
    int EscalationCount,
    DateTime? ValidFromUtc,
    DateTime? ValidToUtc,
    IReadOnlyList<AccessRequestStageDto> Stages);

public interface IGrcGovernanceService
{
    Task<SodSimulationResult> SimulateSodAsync(Guid tenantId, string targetUserId, string[] requestedRoles, string[] requestedTCodes, CancellationToken ct = default);
    Task<QualificationCheckResult> CheckLmsQualificationsAsync(Guid tenantId, string targetUserId, string[] requestedRoles, string[] requestedTCodes, CancellationToken ct = default);
    Task<AccessRequestDetailDto> SubmitAccessRequestAsync(SubmitAccessRequestCommand cmd, CancellationToken ct = default);
    Task<AccessRequestDetailDto> ProcessApprovalDecisionAsync(ApprovalDecisionCommand cmd, CancellationToken ct = default);
    Task<AccessRequestDetailDto?> GetRequestDetailAsync(Guid tenantId, Guid requestId, CancellationToken ct = default);
    Task<IReadOnlyList<AccessRequestDetailDto>> ListRequestsAsync(Guid tenantId, string? approverUserId = null, string? targetUserId = null, CancellationToken ct = default);
    Task<int> EscalateOverdueApprovalsAsync(Guid tenantId, CancellationToken ct = default);

    // UAR Recertification
    Task<Guid> CreateUarCampaignAsync(Guid tenantId, string campaignCode, string name, string cycle, DateTime dueAtUtc, string createdBy, CancellationToken ct = default);
    Task SubmitUarDecisionAsync(Guid tenantId, Guid reviewItemId, string reviewerUserId, string decision, string comments = "", CancellationToken ct = default);
    Task<int> ExpireOverdueUarCampaignsAsync(Guid tenantId, CancellationToken ct = default);

    // EAM Firefighter Log Review
    Task<Guid> CreateFirefighterLogReviewAsync(Guid tenantId, Guid firefighterSessionId, string controllerUserId, string[] executedTCodes, string[] tableChanges, CancellationToken ct = default);
    Task CompleteFirefighterLogReviewAsync(Guid tenantId, Guid reviewId, string controllerUserId, string reviewStatus, string comments = "", CancellationToken ct = default);
}
