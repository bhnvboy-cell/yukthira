using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.MultiPortal;

/// <summary>
/// SAP IPS (Identity Provisioning Service) equivalent.
/// Consumes Joiner / Mover / LeaveOfAbsence / Rehire / Termination / Suspension lifecycle
/// events from hcm_sf (directly or via the Unified Outbox) and provisions/revokes
/// identities, roles, sessions, EAM Firefighter sessions, approvals, and SCIM 2.0 state.
/// </summary>
public class IdentityProvisioningService : IIdentityProvisioningService
{
    private readonly YuktiraDbContext _db;
    private readonly PortalOptions _options;

    public IdentityProvisioningService(YuktiraDbContext db, IOptions<PortalOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<ProvisioningResult> ProcessLifecycleEventAsync(HrLifecycleEvent evt, CancellationToken ct = default)
    {
        var kind = evt.EventKind.Trim();
        return kind.ToUpperInvariant() switch
        {
            "JOINER" or "HIRE" or "REHIRE" => await HandleJoinerAsync(evt, ct),
            "MOVER" or "TRANSFER" or "PROMOTION" => await HandleMoverAsync(evt, ct),
            "LEAVER" or "TERMINATION" or "SUSPENSION" => await HandleLeaverAsync(evt, ct),
            "LEAVEOFABSENCE" => await HandleLeaveOfAbsenceAsync(evt, ct),
            _ => throw new InvalidOperationException($"Unsupported HR lifecycle event kind: {evt.EventKind}")
        };
    }

    private async Task<ProvisioningResult> HandleJoinerAsync(HrLifecycleEvent evt, CancellationToken ct)
    {
        var user = await _db.AdminUsers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.UserId == evt.UserId, ct);
        var created = false;
        if (user == null)
        {
            user = new AdminUserEntity
            {
                UserId = evt.UserId,
                UserName = evt.FullName,
                Email = evt.Email,
                Role = "NORMAL_USER",
                IsActive = true,
                MustChangePassword = true
            };
            var hasher = new PasswordHasher<AdminUserEntity>();
            var tempPwd = Convert.ToBase64String(RandomNumberGenerator.GetBytes(15));
            user.PasswordHash = hasher.HashPassword(user, tempPwd);
            _db.AdminUsers.Add(user);
            created = true;
        }
        else
        {
            user.IsActive = true;
            user.LockedUntil = null;
        }

        // Birthright roles matching Department / Position / WorkLocation
        var birthrightRoles = await FindMatchingBusinessRolesAsync(evt.TenantId, evt.Department, evt.PositionCode, evt.WorkLocation, ct);
        var rolesAssigned = 0;
        foreach (var role in birthrightRoles)
        {
            var roleKey = $"BRM:{role.RoleCode}";
            var exists = await _db.UserRoleAssignments.IgnoreQueryFilters()
                .AnyAsync(a => a.TenantId == evt.TenantId && a.UserId == evt.UserId && a.CompositeRoleId == roleKey && a.Status == "Active", ct);
            if (!exists)
            {
                _db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    TenantId = evt.TenantId,
                    UserId = evt.UserId,
                    CompositeRoleId = roleKey,
                    Status = "Active",
                    AssignedBy = "SAP_IPS_JOINER",
                    AssignedAt = DateTime.UtcNow,
                    ValidFromUtc = DateTime.UtcNow
                });
                rolesAssigned++;
            }
        }

        await UpsertScimLedgerAsync(evt.TenantId, evt.EmployeeNumber, user.Id, active: true, ct);
        _db.GrcAuditLogs.Add(new GrcAuditLogEntity
        {
            TenantId = evt.TenantId,
            EntityType = "IdentityProvisioning",
            EntityId = evt.UserId,
            Action = "IPS_JOINER_PROVISIONED",
            ActorUserId = "SYSTEM_IPS",
            DetailsJson = JsonSerializer.Serialize(new { evt.PositionCode, evt.Department, rolesAssigned, scim = "POST /scim/v2/Users" }),
            OccurredAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return new ProvisioningResult(evt.EventKind, evt.UserId, created, false, rolesAssigned, 0, 0, 0, 0, null, "POST /scim/v2/Users");
    }

    private async Task<ProvisioningResult> HandleMoverAsync(HrLifecycleEvent evt, CancellationToken ct)
    {
        var graceUntil = DateTime.UtcNow.AddDays(Math.Max(1, _options.MoverGracePeriodDays));
        var oldRoles = await FindMatchingBusinessRolesAsync(evt.TenantId, null, evt.PreviousPositionCode, null, ct);
        var newRoles = await FindMatchingBusinessRolesAsync(evt.TenantId, evt.Department, evt.PositionCode, evt.WorkLocation, ct);
        var newRoleCodes = newRoles.Select(r => r.RoleCode).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Queue grace-period revocation for old position roles no longer matched
        var queuedRevocations = 0;
        var activeAssignments = await _db.UserRoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId == evt.TenantId && a.UserId == evt.UserId && a.Status == "Active")
            .ToListAsync(ct);

        var oldRoleKeys = oldRoles.Select(r => $"BRM:{r.RoleCode}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var assignment in activeAssignments)
        {
            var bare = assignment.CompositeRoleId.StartsWith("BRM:", StringComparison.OrdinalIgnoreCase)
                ? assignment.CompositeRoleId[4..]
                : assignment.CompositeRoleId;
            if ((oldRoleKeys.Contains(assignment.CompositeRoleId) || !string.IsNullOrWhiteSpace(evt.PreviousPositionCode)) &&
                !newRoleCodes.Contains(bare))
            {
                assignment.ValidToUtc = graceUntil;
                queuedRevocations++;
            }
        }

        // Automatically submit an Access Change Request in iam_grc for new position roles
        var req = new GrcAccessRequestEntity
        {
            TenantId = evt.TenantId,
            RequestNumber = $"ARQ-MOV-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
            RequestType = "ChangeAccount",
            RequesterUserId = "SYSTEM_IPS",
            TargetUserId = evt.UserId,
            RequestedRolesJson = JsonSerializer.Serialize(newRoleCodes.ToArray()),
            Justification = $"Automated Mover role re-evaluation: {evt.PreviousPositionCode} -> {evt.PositionCode}",
            MsmpPath = "PathA_Standard",
            CurrentStage = "LineManager",
            CurrentApproverUserId = evt.ManagerUserId ?? "admin",
            Status = "PendingApproval",
            SlaDueAtUtc = DateTime.UtcNow.AddHours(_options.DefaultSlaHours)
        };
        _db.GrcAccessRequests.Add(req);
        _db.GrcAccessRequestStages.Add(new GrcAccessRequestStageEntity
        {
            TenantId = evt.TenantId,
            RequestId = req.Id,
            StageOrder = 1,
            StageName = "LineManager",
            ApproverUserId = req.CurrentApproverUserId,
            Decision = "Pending"
        });
        _db.GrcAuditLogs.Add(new GrcAuditLogEntity
        {
            TenantId = evt.TenantId,
            EntityType = "IdentityProvisioning",
            EntityId = evt.UserId,
            Action = "IPS_MOVER_REEVALUATION",
            ActorUserId = "SYSTEM_IPS",
            DetailsJson = JsonSerializer.Serialize(new { evt.PreviousPositionCode, evt.PositionCode, queuedRevocations, requestId = req.Id }),
            OccurredAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return new ProvisioningResult(evt.EventKind, evt.UserId, false, false, 0, queuedRevocations, 0, 0, 0, req.Id, "PATCH /scim/v2/Users");
    }

    private async Task<ProvisioningResult> HandleLeaverAsync(HrLifecycleEvent evt, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var user = await _db.AdminUsers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.UserId == evt.UserId, ct);

        var sessionsRevoked = 0;
        if (user != null)
        {
            user.IsActive = false;
            user.LockedUntil = DateTime.MaxValue; // Immediate SU01 lock

            var tokens = await _db.RefreshTokens.IgnoreQueryFilters()
                .Where(t => t.UserId == user.Id && !t.IsRevoked)
                .ToListAsync(ct);
            foreach (var t in tokens)
            {
                t.IsRevoked = true;
                sessionsRevoked++;
            }
        }

        // Immediately revoke active EAM Firefighter sessions
        var ffSessions = await _db.FirefighterSessions.IgnoreQueryFilters()
            .Where(s => s.TenantId == evt.TenantId && s.UserId == evt.UserId && s.Status == "Active")
            .ToListAsync(ct);
        foreach (var ff in ffSessions)
        {
            ff.Status = "Revoked";
            ff.EndedAtUtc = now;
        }

        // Revoke active role assignments
        var assignments = await _db.UserRoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId == evt.TenantId && a.UserId == evt.UserId && a.Status == "Active")
            .ToListAsync(ct);
        foreach (var a in assignments)
        {
            a.Status = "Revoked";
            a.ValidToUtc = now;
        }

        // Cancel pending GRC access requests
        var pendingReqs = await _db.GrcAccessRequests.IgnoreQueryFilters()
            .Where(r => r.TenantId == evt.TenantId && r.TargetUserId == evt.UserId && r.Status == "PendingApproval")
            .ToListAsync(ct);
        foreach (var r in pendingReqs)
        {
            r.Status = "Cancelled";
            r.CurrentApproverUserId = null;
        }

        if (user != null)
            await UpsertScimLedgerAsync(evt.TenantId, evt.EmployeeNumber, user.Id, active: false, ct);

        _db.GrcAuditLogs.Add(new GrcAuditLogEntity
        {
            TenantId = evt.TenantId,
            EntityType = "IdentityProvisioning",
            EntityId = evt.UserId,
            Action = "IPS_LEAVER_REVOKED",
            ActorUserId = "SYSTEM_IPS",
            DetailsJson = JsonSerializer.Serialize(new
            {
                evt.EventKind,
                sessionsRevoked,
                firefighterSessionsRevoked = ffSessions.Count,
                rolesRevoked = assignments.Count,
                pendingApprovalsCancelled = pendingReqs.Count,
                scim = "PATCH /scim/v2/Users (active=false)"
            }),
            OccurredAtUtc = now
        });

        await _db.SaveChangesAsync(ct);
        return new ProvisioningResult(
            evt.EventKind, evt.UserId, false, true, 0, assignments.Count,
            sessionsRevoked, ffSessions.Count, pendingReqs.Count, null, "PATCH /scim/v2/Users (active:false)");
    }

    private async Task<ProvisioningResult> HandleLeaveOfAbsenceAsync(HrLifecycleEvent evt, CancellationToken ct)
    {
        var user = await _db.AdminUsers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.UserId == evt.UserId, ct);
        if (user != null) user.LockedUntil = DateTime.UtcNow.AddDays(90);

        var ffSessions = await _db.FirefighterSessions.IgnoreQueryFilters()
            .Where(s => s.TenantId == evt.TenantId && s.UserId == evt.UserId && s.Status == "Active")
            .ToListAsync(ct);
        foreach (var ff in ffSessions) { ff.Status = "Revoked"; ff.EndedAtUtc = DateTime.UtcNow; }

        await _db.SaveChangesAsync(ct);
        return new ProvisioningResult(evt.EventKind, evt.UserId, false, true, 0, 0, 0, ffSessions.Count, 0, null, "PATCH /scim/v2/Users (loa)");
    }

    public async Task<int> ExpireTemporaryRolesAsync(Guid tenantId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var expired = await _db.UserRoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId == tenantId && a.Status == "Active" && a.ValidToUtc != null && a.ValidToUtc <= now)
            .ToListAsync(ct);
        foreach (var item in expired)
        {
            item.Status = "Revoked";
            _db.GrcAuditLogs.Add(new GrcAuditLogEntity
            {
                TenantId = tenantId,
                EntityType = "TemporaryRoleExpiry",
                EntityId = $"{item.UserId}:{item.CompositeRoleId}",
                Action = "AUTO_DEPROVISIONED",
                ActorUserId = "SYSTEM_EXPIRY_WORKER",
                OccurredAtUtc = now
            });
        }
        if (expired.Count > 0) await _db.SaveChangesAsync(ct);
        return expired.Count;
    }

    private async Task<List<GrcBusinessRoleEntity>> FindMatchingBusinessRolesAsync(
        Guid tenantId, string? department, string? positionCode, string? location, CancellationToken ct)
    {
        var all = await _db.GrcBusinessRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted)
            .ToListAsync(ct);

        return all.Where(r =>
        {
            var hasRule = !string.IsNullOrWhiteSpace(r.AutoRulePosition)
                || !string.IsNullOrWhiteSpace(r.AutoRuleDepartment)
                || !string.IsNullOrWhiteSpace(r.AutoRuleLocation);
            if (!hasRule) return false;
            var posMatch = string.IsNullOrWhiteSpace(r.AutoRulePosition) ||
                string.Equals(r.AutoRulePosition, positionCode, StringComparison.OrdinalIgnoreCase);
            var deptMatch = string.IsNullOrWhiteSpace(r.AutoRuleDepartment) ||
                string.Equals(r.AutoRuleDepartment, department, StringComparison.OrdinalIgnoreCase);
            var locMatch = string.IsNullOrWhiteSpace(r.AutoRuleLocation) ||
                string.Equals(r.AutoRuleLocation, location, StringComparison.OrdinalIgnoreCase);
            return posMatch && deptMatch && locMatch;
        }).ToList();
    }

    private async Task UpsertScimLedgerAsync(Guid tenantId, string externalId, Guid localUserId, bool active, CancellationToken ct)
    {
        var ext = string.IsNullOrWhiteSpace(externalId) ? localUserId.ToString() : externalId;
        var existing = await _db.ScimResources.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ResourceType == "User" && s.ExternalId == ext, ct);
        var resourceJson = JsonSerializer.Serialize(new { externalId = ext, active });
        if (existing == null)
        {
            _db.ScimResources.Add(new ScimResourceEntity
            {
                TenantId = tenantId,
                ResourceType = "User",
                ExternalId = ext,
                UserId = localUserId,
                ResourceJson = resourceJson,
                DeletedAtUtc = active ? null : DateTime.UtcNow,
                LastActor = "SYSTEM_IPS",
                LastSource = "SAP_IPS"
            });
        }
        else
        {
            existing.ResourceJson = resourceJson;
            existing.LastActor = "SYSTEM_IPS";
            existing.LastSource = "SAP_IPS";
            existing.DeletedAtUtc = active ? null : DateTime.UtcNow;
        }
    }
}

/// <summary>
/// Unified Outbox subscriber that forwards hr.lifecycle.* events into IIdentityProvisioningService.
/// </summary>
public class HrLifecycleOutboxAdapter : IOutboxEventAdapter
{
    private readonly IIdentityProvisioningService _ips;

    public HrLifecycleOutboxAdapter(IIdentityProvisioningService ips) => _ips = ips;

    public bool CanHandle(string eventType) =>
        eventType.StartsWith("hr.lifecycle.", StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default)
    {
        var evt = JsonSerializer.Deserialize<HrLifecycleEvent>(message.PayloadJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (evt != null)
            await _ips.ProcessLifecycleEventAsync(evt, ct);
    }
}
