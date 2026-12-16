using YuktiraERP.Core.Domain.Common;

namespace YuktiraERP.Core.MultiPortal;

public enum PortalKind
{
    Erp,
    Talent,
    Access
}

public class PortalOptions
{
    public const string SectionName = "Portals";
    public string RootDomain { get; set; } = "yuktira.local";
    public string? CookieDomain { get; set; }
    public string? WebAuthnRpId { get; set; }
    public string DataProtectionKeyPath { get; set; } = "keys";
    public bool EnforceHostFencing { get; set; } = true;
    public string Scheme { get; set; } = "https";
    public string ErpSubdomain { get; set; } = "erp";
    public string TalentSubdomain { get; set; } = "talent";
    public string AccessSubdomain { get; set; } = "access";
    public int DefaultSlaHours { get; set; } = 48;
    public int MoverGracePeriodDays { get; set; } = 7;

    public string GetBaseUrl(PortalKind portal) => portal switch
    {
        PortalKind.Talent => $"{Scheme}://{TalentSubdomain}.{RootDomain}",
        PortalKind.Access => $"{Scheme}://{AccessSubdomain}.{RootDomain}",
        _ => $"{Scheme}://{ErpSubdomain}.{RootDomain}"
    };
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequiresTCodeAttribute : Attribute
{
    public string TCode { get; }
    public RequiresTCodeAttribute(string tcode) => TCode = tcode.Trim().ToUpperInvariant();
}

public static class PortalPolicy
{
    public static PortalKind ResolvePortal(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return PortalKind.Erp;
        var hostOnly = host.Split(':')[0].Trim().ToLowerInvariant();
        if (hostOnly.StartsWith("talent.", StringComparison.Ordinal)) return PortalKind.Talent;
        if (hostOnly.StartsWith("access.", StringComparison.Ordinal)) return PortalKind.Access;
        return PortalKind.Erp;
    }

    public static bool IsTalentTCode(string tcode)
    {
        var code = (tcode ?? "").Trim().ToUpperInvariant();
        return code.StartsWith("PA", StringComparison.Ordinal) || code.StartsWith("SF", StringComparison.Ordinal);
    }

    public static bool IsAccessTCode(string tcode)
    {
        var code = (tcode ?? "").Trim().ToUpperInvariant();
        return code.StartsWith("SU", StringComparison.Ordinal) || code.StartsWith("GRC", StringComparison.Ordinal);
    }

    public static bool IsTCodeAllowedOnPortal(PortalKind portal, string tcode) => portal switch
    {
        PortalKind.Talent => IsTalentTCode(tcode),
        PortalKind.Access => IsAccessTCode(tcode),
        PortalKind.Erp => true,
        _ => true
    };

    public static PortalKind GetTargetPortalForTCode(string tcode)
    {
        if (IsTalentTCode(tcode)) return PortalKind.Talent;
        if (IsAccessTCode(tcode)) return PortalKind.Access;
        return PortalKind.Erp;
    }
}

public record HrLifecycleEvent(
    string EventKind, // Joiner, Mover, LeaveOfAbsence, Rehire, Termination, Suspension
    string UserId,
    string EmployeeNumber,
    string FullName,
    string Email,
    string Department,
    string PositionCode,
    string? PreviousPositionCode,
    string WorkLocation,
    string? ManagerUserId,
    Guid TenantId) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; } = DateTime.UtcNow;
    public string EventType => $"hr.lifecycle.{EventKind.ToLowerInvariant()}";
}

public record ProvisioningResult(
    string EventKind,
    string UserId,
    bool UserCreated,
    bool AccountLocked,
    int RolesAssigned,
    int RolesQueuedForRevocation,
    int SessionsRevoked,
    int FirefighterSessionsRevoked,
    int PendingApprovalsCancelled,
    Guid? CreatedAccessRequestId,
    string ScimOperation);

public interface IIdentityProvisioningService
{
    Task<ProvisioningResult> ProcessLifecycleEventAsync(HrLifecycleEvent evt, CancellationToken ct = default);
    Task<int> ExpireTemporaryRolesAsync(Guid tenantId, CancellationToken ct = default);
}
