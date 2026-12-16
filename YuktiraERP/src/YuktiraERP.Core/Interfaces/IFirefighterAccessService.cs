namespace YuktiraERP.Core.Interfaces;

public record FirefighterActionEntry(DateTime TimestampUtc, string Module, string Activity, string Path);

public record FirefighterSessionDto(
    Guid Id,
    string UserId,
    string ElevatedPosition,
    string TicketReference,
    string Reason,
    string GrantedBy,
    DateTime StartedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? EndedAtUtc,
    string? EndedBy,
    string Status,
    IReadOnlyList<FirefighterActionEntry> Actions);

public record FirefighterStartResult(bool Success, string? Error, FirefighterSessionDto? Session);

/// <summary>
/// SAP GRC EAM-style time-boxed emergency ("firefighter") access with mandatory ticket reference,
/// maker-checker grant rule, automatic expiration, and action audit logging.
/// </summary>
public interface IFirefighterAccessService
{
    Task<FirefighterStartResult> StartSessionAsync(
        Guid tenantId,
        string userId,
        string ticketReference,
        string reason,
        string grantedBy,
        string elevatedPosition = "ADMIN",
        int durationHours = 4);

    Task<bool> EndSessionAsync(Guid tenantId, Guid sessionId, string endedBy);

    Task<FirefighterSessionDto?> GetActiveSessionAsync(Guid tenantId, string userId, DateTime? asOfUtc = null);

    Task<IReadOnlyList<FirefighterSessionDto>> GetSessionsAsync(Guid tenantId, bool activeOnly = false, DateTime? asOfUtc = null);

    Task LogActionAsync(Guid tenantId, Guid sessionId, string module, string activity, string path);
}
