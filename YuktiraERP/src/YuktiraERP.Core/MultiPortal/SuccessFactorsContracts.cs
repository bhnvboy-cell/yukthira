namespace YuktiraERP.Core.MultiPortal;

public record HireEmployeeCommand(
    Guid TenantId,
    string EmployeeNumber,
    string UserId,
    string FullName,
    string Email,
    string PositionCode,
    string JobClassification,
    string Department,
    string OrgUnit,
    string CostCenter,
    string WorkLocation,
    string? ManagerUserId,
    string? MatrixManagerUserId = null);

public record UpdateJobInfoCommand(
    Guid TenantId,
    string UserId,
    string NewPositionCode,
    string Department,
    string OrgUnit,
    string CostCenter,
    string WorkLocation,
    string? ManagerUserId,
    string ActorUserId);

public record TerminateEmployeeCommand(
    Guid TenantId,
    string UserId,
    string Reason,
    string ActorUserId);

public record GoalSubmitValidationResult(
    bool IsValid,
    int GoalCount,
    decimal TotalWeightagePercent,
    IReadOnlyList<string> Errors);

public record RuleEvaluationResult(
    bool Passed,
    IReadOnlyList<string> TriggeredRules,
    IReadOnlyList<string> Messages,
    IReadOnlyList<string> Errors);

public record NineBoxSummaryDto(
    int Cell,
    string Label,
    int Count,
    IReadOnlyList<string> EmployeeUserIds);

public interface ISfBusinessRuleEngine
{
    Task<RuleEvaluationResult> EvaluateAsync(
        Guid tenantId,
        string entityName,
        string triggerEvent, // onInit, onChange, onSave, onPostSave
        IDictionary<string, object?> context,
        CancellationToken ct = default);
}

public interface ISuccessFactorsService
{
    Task<(Guid ProfileId, ProvisioningResult Provisioning)> HireEmployeeAsync(HireEmployeeCommand cmd, CancellationToken ct = default);
    Task<(ProvisioningResult? MoverProvisioning, RuleEvaluationResult RuleResult)> UpdateJobInfoAsync(UpdateJobInfoCommand cmd, CancellationToken ct = default);
    Task<ProvisioningResult> TerminateEmployeeAsync(TerminateEmployeeCommand cmd, CancellationToken ct = default);
    Task<bool> CanAccessTargetPopulationAsync(Guid tenantId, string actorUserId, string targetUserId, string action = "View", CancellationToken ct = default);
    Task<GoalSubmitValidationResult> SubmitGoalPlanAsync(Guid tenantId, string ownerUserId, int cycleYear, CancellationToken ct = default);
    Task<(Guid ReviewId, decimal WeightedScore, int NineBoxCell)> SavePerformanceReviewAsync(
        Guid tenantId, string employeeUserId, string reviewCycle, decimal selfRating,
        decimal peer360Rating, decimal managerRating, decimal goalScore, decimal competencyScore,
        string potentialRating, string comments = "", CancellationToken ct = default);
    Task<IReadOnlyList<NineBoxSummaryDto>> GetNineBoxGridAsync(Guid tenantId, string reviewCycle, CancellationToken ct = default);
    Task<Guid> RecordCourseCompletionAsync(Guid tenantId, string userId, string courseCode, decimal scorePercent, CancellationToken ct = default);
}
