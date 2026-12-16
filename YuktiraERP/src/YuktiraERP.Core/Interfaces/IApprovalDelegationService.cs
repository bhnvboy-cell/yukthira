namespace YuktiraERP.Core.Interfaces;

public record ApprovalDelegationDto(
    Guid Id,
    Guid DelegatorId,
    Guid SubstituteId,
    string Module,
    DateTime ValidFromUtc,
    DateTime ValidToUtc,
    string Reason,
    bool IsActive,
    string CreatedBy);

public record ApprovalDelegationResult(bool Success, string? Error, ApprovalDelegationDto? Delegation);

/// <summary>
/// SAP-style approval substitution (out-of-office delegation with validity date ranges and optional module scope).
/// </summary>
public interface IApprovalDelegationService
{
    Task<ApprovalDelegationResult> CreateAsync(
        Guid tenantId,
        Guid delegatorId,
        Guid substituteId,
        DateTime validFromUtc,
        DateTime validToUtc,
        string? module,
        string? reason,
        string createdBy);

    Task<bool> RevokeAsync(Guid tenantId, Guid delegationId);

    Task<IReadOnlyList<ApprovalDelegationDto>> GetActiveAsync(Guid tenantId, DateTime? asOfUtc = null);

    Task<IReadOnlyList<ApprovalDelegationDto>> GetForUserAsync(Guid tenantId, Guid userId);

    /// <summary>
    /// Returns the active substitute for <paramref name="approverId"/> if one is configured for the date/module,
    /// preferring module-specific delegation over global delegation. Returns <paramref name="approverId"/> otherwise.
    /// </summary>
    Task<Guid> ResolveEffectiveApproverAsync(Guid tenantId, Guid approverId, string? module = null, DateTime? asOfUtc = null);
}
