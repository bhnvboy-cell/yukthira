namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Status management (A10): system status set by actions, user status per object
/// type, allowed transitions, and which actions each status permits. Every
/// transition is written to an insert-only status log.
/// </summary>
public interface IStatusManagementService
{
    /// <summary>
    /// Validates a transition against the configured rules and, when allowed,
    /// records it in the insert-only status log. Idempotent: replaying the same
    /// transition for the same document returns AlreadyApplied without a new log row.
    /// </summary>
    Task<StatusTransitionResult> TryTransitionAsync(Guid tenantId, string objectType, string objectId,
        string fromStatus, string toStatus, string actionCode, string actor, string? reason = null);

    Task<List<string>> GetAllowedTransitionsAsync(Guid tenantId, string objectType, string fromStatus);

    Task<List<StatusLogEntry>> GetHistoryAsync(Guid tenantId, string objectType, string objectId);

    /// <summary>Seeds the default transition rules for a tenant (idempotent).</summary>
    Task SeedDefaultsAsync(Guid tenantId);
}

public record StatusTransitionResult(bool Allowed, bool AlreadyApplied, string Message);

public record StatusLogEntry(string ObjectType, string ObjectId, string FromStatus, string ToStatus,
    string ActionCode, string Actor, DateTime OccurredAtUtc, string Reason);
