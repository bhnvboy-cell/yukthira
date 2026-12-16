using YuktiraERP.Core.Dtos;

namespace YuktiraERP.Core.Interfaces;

public interface IConditionPricingService
{
    Task<ConditionPricingResult> SimulateAsync(
        Guid tenantId,
        PriceContext context,
        DateTime asOf,
        string? idempotencyKey = null,
        bool persistTrace = false,
        CancellationToken ct = default);

    Task<Guid> CreateConditionRecordAsync(
        Guid tenantId,
        CreateConditionRecordRequest request,
        CancellationToken ct = default);

    Task<RebateSettlementResult> SettleRebateAccrualAsync(
        Guid tenantId,
        RebateSettlementRequest request,
        CancellationToken ct = default);
}

public interface ICostingCloseService
{
    Task<CostRollupResult> RollUpAsync(Guid tenantId, CostRollupRequest request, CancellationToken ct = default);
    Task<CostSettlementResult> SettleAsync(Guid tenantId, CostSettlementRequest request, CancellationToken ct = default);
}

public interface IPayrollRuleSetService
{
    Task<CountryRuleSetDto> RegisterRuleSetAsync(Guid tenantId, RegisterRuleSetRequest request, CancellationToken ct = default);
    Task<CountryRuleSetDto?> GetEffectiveRuleSetAsync(Guid tenantId, string country, DateTime asOf, CancellationToken ct = default);
    Task<PayrollRunResult> RunPayrollAsync(Guid tenantId, PayrollRunRequest request, CancellationToken ct = default);
    Task<EosbAccrualResult> CalculateEosbAsync(Guid tenantId, EosbRequest request, CancellationToken ct = default);
    Task<WpsBatchResult> GenerateWpsBatchAsync(Guid tenantId, Guid runId, string formatVersion, CancellationToken ct = default);
}

public interface IEnterpriseAuthorizationService
{
    Task<AuthorizationDecision> AuthorizeAsync(
        Actor actor,
        string permissionKey,
        ResourceScope scope,
        CancellationToken ct = default);
}

public interface IFieldPolicy
{
    Task<FieldPolicyResult> ApplyAsync(
        Actor actor,
        string purpose,
        IReadOnlyDictionary<string, object?> payload,
        CancellationToken ct = default);
}

public interface IStepUpChallengeService
{
    Task<StepUpChallenge> IssueAsync(
        Actor actor,
        string action,
        string audience,
        TimeSpan? ttl = null,
        CancellationToken ct = default);

    Task<bool> ConsumeAsync(
        Actor actor,
        string action,
        string challengeId,
        string nonce,
        CancellationToken ct = default);
}

public record ScimUserUpsert(
    Guid TenantId,
    string Actor,
    string Source,
    string UserName,
    string Email,
    string? Role,
    bool Active,
    string? ExternalId);

public record ScimUserResult(
    Guid UserId,
    string UserName,
    string Email,
    string Role,
    bool Active,
    string? ExternalId,
    bool Created)
{
    public int Version { get; init; }
}

public record ScimUserPatch(
    string? UserName = null,
    string? Email = null,
    string? Role = null,
    bool? Active = null,
    string? ExternalId = null,
    bool ClearExternalId = false)
{
    public string Actor { get; init; } = "scim";
    public string Source { get; init; } = "SCIM";
}

public record ScimGroupMember(Guid UserId, string UserName);

public record ScimGroupResult(
    string Id,
    string DisplayName,
    IReadOnlyList<ScimGroupMember> Members)
{
    public int Version { get; init; }
}

public sealed class ScimPreconditionFailedException : Exception
{
    public ScimPreconditionFailedException(string message) : base(message) { }
}

public interface IScimProvisioner
{
    Task<ScimUserResult> UpsertUserAsync(ScimUserUpsert request, CancellationToken ct = default);
    Task<bool> DeactivateUserAsync(Guid tenantId, Guid userId, string actor, string source, CancellationToken ct = default);
    Task<IReadOnlyList<ScimUserResult>> ListUsersAsync(Guid tenantId, int startIndex, int count, CancellationToken ct = default);
    Task<ScimUserResult?> GetUserAsync(Guid tenantId, Guid userId, CancellationToken ct = default);
    Task<ScimUserResult?> ReplaceUserAsync(
        Guid tenantId, Guid userId, ScimUserUpsert request, int? expectedVersion, CancellationToken ct = default);
    Task<ScimUserResult?> PatchUserAsync(
        Guid tenantId, Guid userId, ScimUserPatch patch, int? expectedVersion, CancellationToken ct = default);
    Task<IReadOnlyList<ScimGroupResult>> ListGroupsAsync(Guid tenantId, CancellationToken ct = default);
    Task<ScimGroupResult?> GetGroupAsync(Guid tenantId, string groupId, CancellationToken ct = default);
    Task<ScimGroupResult?> PatchGroupMembersAsync(
        Guid tenantId, string groupId,
        IReadOnlyCollection<Guid> addUserIds, IReadOnlyCollection<Guid> removeUserIds,
        string actor, string source, int? expectedVersion, CancellationToken ct = default);
}
