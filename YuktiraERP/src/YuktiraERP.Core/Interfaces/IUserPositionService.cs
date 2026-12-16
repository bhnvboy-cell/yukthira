using YuktiraERP.Core.Security;

namespace YuktiraERP.Core.Interfaces;

public record PositionAssignResult(bool Success, string? Error, IReadOnlyList<SodConflict> Conflicts);

public record AccessReviewItemDto(
    Guid AssignmentId,
    string UserId,
    string PositionCode,
    string AssignedBy,
    DateTime AssignedAt,
    DateTime? ValidFromUtc,
    DateTime? ValidToUtc,
    bool IsExpired,
    bool IsNotYetActive,
    DateTime? LastReviewedAtUtc,
    string? LastReviewedBy,
    bool NeedsReview,
    IReadOnlyList<SodConflict> UserConflicts);

/// <summary>Assigns job-position templates to users, enforces validity dates, runs periodic access reviews, and answers per-module activity checks.</summary>
public interface IUserPositionService
{
    /// <summary>Returns positions active for the user at <paramref name="asOfUtc"/> (defaults to now).</summary>
    Task<IReadOnlyList<string>> GetPositionsAsync(Guid tenantId, string userId, DateTime? asOfUtc = null);

    /// <summary>Assigns a position (with optional validity window and org-level scope). Fails with the conflict list if segregation of duties would be violated, unless allowConflicts is set.</summary>
    Task<PositionAssignResult> AssignAsync(
        Guid tenantId,
        string userId,
        string positionCode,
        string assignedBy,
        bool allowConflicts = false,
        DateTime? validFromUtc = null,
        DateTime? validToUtc = null,
        string? allowedPlants = null,
        string? allowedCompanyCodes = null,
        decimal? maxAmount = null);

    Task<bool> RevokeAsync(Guid tenantId, string userId, string positionCode);

    /// <summary>
    /// True when the user may perform the activity in the module. Users holding no active position
    /// are not restricted by positions (legacy rank-based behaviour), unless strict is true.
    /// </summary>
    Task<bool> HasAuthorityAsync(Guid tenantId, string userId, string module, Authority activity, bool strict = false, DateTime? asOfUtc = null);

    /// <summary>
    /// Checks module activity plus SAP-style org-level restrictions (Plant, Company Code, Max Amount)
    /// across the user's active positions.
    /// </summary>
    Task<bool> HasOrgAuthorityAsync(
        Guid tenantId,
        string userId,
        string module,
        Authority activity,
        string? plant = null,
        string? companyCode = null,
        decimal? amount = null,
        bool strict = false,
        DateTime? asOfUtc = null);

    /// <summary>Returns all active position assignments in the tenant for periodic recertification, flagging stale, expired, and SoD-conflicting items.</summary>
    Task<IReadOnlyList<AccessReviewItemDto>> GetAccessReviewAsync(Guid tenantId, int staleAfterDays = 90, DateTime? asOfUtc = null);

    /// <summary>Certifies an assignment during an access review (optionally extending or setting ValidToUtc).</summary>
    Task<bool> CertifyAsync(Guid tenantId, Guid assignmentId, string reviewer, DateTime? newValidToUtc = null);
}
