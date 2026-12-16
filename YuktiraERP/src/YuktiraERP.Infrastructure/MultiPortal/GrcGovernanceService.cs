using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.MultiPortal;

public class GrcGovernanceService : IGrcGovernanceService
{
    private readonly YuktiraDbContext _db;
    private readonly PortalOptions _options;

    private static readonly string[] SensitiveTCodePrefixes = ["SU", "GRC", "SE", "SM", "STMS"];

    public GrcGovernanceService(YuktiraDbContext db, IOptions<PortalOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public async Task<SodSimulationResult> SimulateSodAsync(
        Guid tenantId,
        string targetUserId,
        string[] requestedRoles,
        string[] requestedTCodes,
        CancellationToken ct = default)
    {
        var effectiveTCodes = new HashSet<string>(
            (requestedTCodes ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().ToUpperInvariant()),
            StringComparer.OrdinalIgnoreCase);

        // Include existing active roles for the target user
        var existingAssignments = await _db.UserRoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId == tenantId && a.UserId == targetUserId && a.Status == "Active")
            .Select(a => a.CompositeRoleId)
            .ToListAsync(ct);

        var allRoleCodes = new HashSet<string>(
            (requestedRoles ?? []).Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()),
            StringComparer.OrdinalIgnoreCase);
        foreach (var a in existingAssignments)
        {
            var bare = a.StartsWith("BRM:", StringComparison.OrdinalIgnoreCase) ? a[4..]
                : a.StartsWith("POS:", StringComparison.OrdinalIgnoreCase) ? a[4..]
                : a;
            allRoleCodes.Add(bare);
        }

        if (allRoleCodes.Count > 0)
        {
            var brmRoles = await _db.GrcBusinessRoles.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenantId && !r.IsDeleted)
                .ToListAsync(ct);

            foreach (var role in brmRoles.Where(r => allRoleCodes.Contains(r.RoleCode)))
            {
                foreach (var tc in SplitCsv(role.IncludedTCodesCsv))
                    effectiveTCodes.Add(tc);
            }
        }

        var rules = await _db.GrcSodRules.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.IsActive && !r.IsDeleted)
            .ToListAsync(ct);

        var conflicts = new List<SodConflictDto>();
        foreach (var rule in rules)
        {
            var funcA = SplitCsv(rule.FunctionATCodesCsv).Where(effectiveTCodes.Contains).ToArray();
            var funcB = SplitCsv(rule.FunctionBTCodesCsv).Where(effectiveTCodes.Contains).ToArray();
            if (funcA.Length > 0 && funcB.Length > 0)
            {
                conflicts.Add(new SodConflictDto(
                    rule.RiskId, rule.RiskName, rule.BusinessProcess, rule.Severity,
                    rule.FunctionACode, funcA, rule.FunctionBCode, funcB));
            }
        }

        var highest = "None";
        if (conflicts.Any(c => c.Severity.Equals("Critical", StringComparison.OrdinalIgnoreCase))) highest = "Critical";
        else if (conflicts.Any(c => c.Severity.Equals("High", StringComparison.OrdinalIgnoreCase))) highest = "High";
        else if (conflicts.Any(c => c.Severity.Equals("Medium", StringComparison.OrdinalIgnoreCase))) highest = "Medium";
        else if (conflicts.Any(c => c.Severity.Equals("Low", StringComparison.OrdinalIgnoreCase))) highest = "Low";

        return new SodSimulationResult(highest, conflicts);
    }

    public async Task<QualificationCheckResult> CheckLmsQualificationsAsync(
        Guid tenantId,
        string targetUserId,
        string[] requestedRoles,
        string[] requestedTCodes,
        CancellationToken ct = default)
    {
        var roleSet = new HashSet<string>(requestedRoles ?? [], StringComparer.OrdinalIgnoreCase);
        var tcodeSet = new HashSet<string>((requestedTCodes ?? []).Select(t => t.Trim().ToUpperInvariant()), StringComparer.OrdinalIgnoreCase);

        var brmRoles = await _db.GrcBusinessRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted)
            .ToListAsync(ct);

        var explicitRequiredCourses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in brmRoles.Where(r => roleSet.Contains(r.RoleCode)))
        {
            foreach (var tc in SplitCsv(r.IncludedTCodesCsv)) tcodeSet.Add(tc);
            foreach (var cc in SplitCsv(r.RequiredCourseCodesCsv)) explicitRequiredCourses.Add(cc);
        }

        var courses = await _db.SfLmsCourses.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.IsMandatory && !c.IsDeleted)
            .ToListAsync(ct);

        var applicable = courses.Where(c =>
            explicitRequiredCourses.Contains(c.CourseCode) ||
            SplitCsv(c.MappedRoleCodesCsv).Any(roleSet.Contains) ||
            SplitCsv(c.MappedTCodesCsv).Any(tcodeSet.Contains)).ToList();

        if (applicable.Count == 0)
            return new QualificationCheckResult("Compliant", [], []);

        var now = DateTime.UtcNow;
        var validCompletions = await _db.SfLmsCompletions.IgnoreQueryFilters()
            .Where(comp => comp.TenantId == tenantId && comp.UserId == targetUserId
                && comp.Status == "Completed"
                && (comp.ExpiresAtUtc == null || comp.ExpiresAtUtc > now))
            .Select(comp => comp.CourseCode)
            .ToListAsync(ct);
        var completedSet = new HashSet<string>(validCompletions, StringComparer.OrdinalIgnoreCase);

        var hardBlocked = new List<string>();
        var gracePeriod = new List<string>();
        foreach (var course in applicable)
        {
            if (completedSet.Contains(course.CourseCode)) continue;
            if (course.GateMode.Equals("HardBlock", StringComparison.OrdinalIgnoreCase))
                hardBlocked.Add(course.CourseCode);
            else if (course.GateMode.Equals("GracePeriodWarning", StringComparison.OrdinalIgnoreCase))
                gracePeriod.Add(course.CourseCode);
        }

        var status = hardBlocked.Count > 0
            ? "BlockedByMissingCertification"
            : gracePeriod.Count > 0 ? "GracePeriodAllowed" : "Compliant";

        return new QualificationCheckResult(status, hardBlocked, gracePeriod);
    }

    public async Task<AccessRequestDetailDto> SubmitAccessRequestAsync(SubmitAccessRequestCommand cmd, CancellationToken ct = default)
    {
        var sod = await SimulateSodAsync(cmd.TenantId, cmd.TargetUserId, cmd.RequestedRoles, cmd.RequestedTCodes, ct);
        var qual = await CheckLmsQualificationsAsync(cmd.TenantId, cmd.TargetUserId, cmd.RequestedRoles, cmd.RequestedTCodes, ct);

        var brmRoles = await _db.GrcBusinessRoles.IgnoreQueryFilters()
            .Where(r => r.TenantId == cmd.TenantId && !r.IsDeleted)
            .ToListAsync(ct);
        var requestedRoleEntities = brmRoles.Where(r => cmd.RequestedRoles.Contains(r.RoleCode, StringComparer.OrdinalIgnoreCase)).ToList();

        var isSensitive = requestedRoleEntities.Any(r => r.IsSensitive) ||
            (cmd.RequestedTCodes ?? []).Any(tc => SensitiveTCodePrefixes.Any(p => tc.StartsWith(p, StringComparison.OrdinalIgnoreCase)));

        var msmpPath = isSensitive
            ? "PathC_SensitiveBasis"
            : (sod.HighestRiskLevel is "High" or "Critical")
                ? "PathB_SodRisk"
                : "PathA_Standard";

        // Resolve Line Manager from hcm_sf.employee_profiles if not provided
        var emp = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == cmd.TenantId && e.UserId == cmd.TargetUserId && !e.IsDeleted, ct);
        var lineManager = !string.IsNullOrWhiteSpace(cmd.LineManagerUserId) ? cmd.LineManagerUserId : emp?.ManagerUserId;
        var roleOwner = requestedRoleEntities.FirstOrDefault()?.OwnerUserId ?? "role_owner";

        // Build MSMP stages according to path
        var stageTemplates = msmpPath switch
        {
            "PathC_SensitiveBasis" => new (string Name, string? Approver)[]
            {
                ("LineManager", lineManager),
                ("ItSecurityDirector", "security_director")
            },
            "PathB_SodRisk" => new (string Name, string? Approver)[]
            {
                ("LineManager", lineManager),
                ("RoleOwner", roleOwner),
                ("SodRiskOwner", "compliance_officer"),
                ("SecurityAdmin", "security_admin")
            },
            _ => new (string Name, string? Approver)[]
            {
                ("LineManager", lineManager)
            }
        };

        var isBlockedByCert = qual.QualificationStatus == "BlockedByMissingCertification";
        var req = new GrcAccessRequestEntity
        {
            TenantId = cmd.TenantId,
            RequestNumber = $"ARQ-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}",
            RequestType = string.IsNullOrWhiteSpace(cmd.RequestType) ? "AssignRole" : cmd.RequestType,
            RequesterUserId = cmd.RequesterUserId,
            TargetUserId = cmd.TargetUserId,
            RequestedRolesJson = JsonSerializer.Serialize(cmd.RequestedRoles ?? []),
            RequestedTCodesJson = JsonSerializer.Serialize(cmd.RequestedTCodes ?? []),
            Justification = cmd.Justification ?? "",
            ValidFromUtc = cmd.ValidFromUtc ?? DateTime.UtcNow,
            ValidToUtc = cmd.ValidToUtc,
            MsmpPath = msmpPath,
            Status = isBlockedByCert ? "BlockedByMissingCertification" : "PendingApproval",
            SodRiskLevel = sod.HighestRiskLevel,
            SodRiskSummaryJson = JsonSerializer.Serialize(sod.Conflicts),
            QualificationStatus = qual.QualificationStatus,
            SlaDueAtUtc = DateTime.UtcNow.AddHours(_options.DefaultSlaHours)
        };

        var stages = new List<GrcAccessRequestStageEntity>();
        for (var i = 0; i < stageTemplates.Length; i++)
        {
            var (stageName, rawApprover) = stageTemplates[i];
            var (effectiveApprover, delegatedFrom, detoured) = await ResolveApproverWithDelegationAndDetourAsync(
                cmd.TenantId, rawApprover, cmd.RequesterUserId, cmd.TargetUserId, ct);

            stages.Add(new GrcAccessRequestStageEntity
            {
                TenantId = cmd.TenantId,
                RequestId = req.Id,
                StageOrder = i + 1,
                StageName = stageName,
                ApproverUserId = effectiveApprover,
                DelegatedFromUserId = delegatedFrom,
                Decision = isBlockedByCert ? "Blocked" : "Pending",
                Comments = detoured ? "Detoured automatically to SecurityAdmin (no valid stage approver)" : ""
            });
        }

        req.CurrentStage = stages[0].StageName;
        req.CurrentApproverUserId = isBlockedByCert ? null : stages[0].ApproverUserId;

        _db.GrcAccessRequests.Add(req);
        _db.GrcAccessRequestStages.AddRange(stages);
        _db.GrcAuditLogs.Add(new GrcAuditLogEntity
        {
            TenantId = cmd.TenantId,
            EntityType = "GrcAccessRequest",
            EntityId = req.Id.ToString(),
            Action = isBlockedByCert ? "ARQ_BLOCKED_MISSING_LMS_CERT" : "ARQ_SUBMITTED",
            ActorUserId = cmd.RequesterUserId,
            DetailsJson = JsonSerializer.Serialize(new { req.RequestNumber, msmpPath, sod = sod.HighestRiskLevel, qual.QualificationStatus }),
            OccurredAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return ToDetailDto(req, stages);
    }

    public async Task<AccessRequestDetailDto> ProcessApprovalDecisionAsync(ApprovalDecisionCommand cmd, CancellationToken ct = default)
    {
        var req = await _db.GrcAccessRequests.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == cmd.TenantId && r.Id == cmd.RequestId, ct)
            ?? throw new KeyNotFoundException("Access request not found.");

        if (req.Status != "PendingApproval")
            throw new InvalidOperationException($"Request is in status '{req.Status}' and cannot be acted upon.");

        // Strict Maker-Checker enforcement
        if (string.Equals(cmd.ActorUserId, req.RequesterUserId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cmd.ActorUserId, req.TargetUserId, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Maker-Checker violation: approver cannot approve their own request or a request targeting themselves.");
        }

        var stages = await _db.GrcAccessRequestStages.IgnoreQueryFilters()
            .Where(s => s.TenantId == cmd.TenantId && s.RequestId == req.Id)
            .OrderBy(s => s.StageOrder)
            .ToListAsync(ct);

        var currentStage = stages.FirstOrDefault(s => s.StageName == req.CurrentStage && s.Decision == "Pending")
            ?? throw new InvalidOperationException("No pending stage found for this request.");

        var decision = cmd.Decision.Trim();
        var now = DateTime.UtcNow;

        if (decision.Equals("ForwardToDelegate", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(cmd.ForwardToUserId))
                throw new InvalidOperationException("ForwardToUserId is required.");
            currentStage.DelegatedFromUserId = currentStage.ApproverUserId;
            currentStage.ApproverUserId = cmd.ForwardToUserId;
            currentStage.Comments = string.IsNullOrWhiteSpace(cmd.Comments) ? "Forwarded to delegate" : cmd.Comments;
            req.CurrentApproverUserId = cmd.ForwardToUserId;
            req.Version++;
            await _db.SaveChangesAsync(ct);
            return ToDetailDto(req, stages);
        }

        if (decision.Equals("ReturnForClarification", StringComparison.OrdinalIgnoreCase))
        {
            currentStage.Decision = "Returned";
            currentStage.Comments = cmd.Comments;
            currentStage.DecidedAtUtc = now;
            req.Status = "ReturnedForClarification";
            req.CurrentApproverUserId = req.RequesterUserId;
            req.Version++;
            await _db.SaveChangesAsync(ct);
            return ToDetailDto(req, stages);
        }

        if (decision.Equals("Reject", StringComparison.OrdinalIgnoreCase))
        {
            currentStage.Decision = "Rejected";
            currentStage.Comments = cmd.Comments;
            currentStage.DecidedAtUtc = now;
            req.Status = "Rejected";
            req.CurrentApproverUserId = null;
            req.Version++;
            await _db.SaveChangesAsync(ct);
            return ToDetailDto(req, stages);
        }

        // Approve path: Path B SodRiskOwner stage requires an active Mitigating Control ID!
        if (req.MsmpPath == "PathB_SodRisk" && currentStage.StageName == "SodRiskOwner")
        {
            var controlCode = !string.IsNullOrWhiteSpace(cmd.MitigatingControlId) ? cmd.MitigatingControlId : req.MitigatingControlId;
            if (string.IsNullOrWhiteSpace(controlCode))
                throw new InvalidOperationException("High/Critical SoD risk requires a MitigatingControlId before SoD Risk Owner approval.");

            var validControl = await _db.GrcMitigatingControls.IgnoreQueryFilters()
                .AnyAsync(c => c.TenantId == cmd.TenantId && c.ControlCode == controlCode && c.IsActive && !c.IsDeleted, ct);
            if (!validControl)
                throw new InvalidOperationException($"Mitigating control '{controlCode}' does not exist or is inactive.");

            req.MitigatingControlId = controlCode;
            currentStage.MitigatingControlId = controlCode;
        }

        currentStage.Decision = "Approved";
        currentStage.ApproverUserId = cmd.ActorUserId;
        currentStage.Comments = cmd.Comments;
        currentStage.DecidedAtUtc = now;

        var nextStage = stages.FirstOrDefault(s => s.StageOrder > currentStage.StageOrder && s.Decision == "Pending");
        if (nextStage != null)
        {
            req.CurrentStage = nextStage.StageName;
            req.CurrentApproverUserId = nextStage.ApproverUserId;
            req.SlaDueAtUtc = now.AddHours(_options.DefaultSlaHours);
        }
        else
        {
            // All stages approved -> Auto-Provision!
            await AutoProvisionApprovedRequestAsync(req, ct);
            req.CurrentStage = "AutoProvision";
            req.CurrentApproverUserId = null;
            req.Status = "Provisioned";
            stages.Add(new GrcAccessRequestStageEntity
            {
                TenantId = cmd.TenantId,
                RequestId = req.Id,
                StageOrder = stages.Count + 1,
                StageName = "AutoProvision",
                ApproverUserId = "SYSTEM_PROVISIONER",
                Decision = "AutoProvisioned",
                Comments = "Provisioned automatically upon final MSMP approval",
                DecidedAtUtc = now
            });
            _db.GrcAccessRequestStages.Add(stages[^1]);
        }

        req.Version++;
        _db.GrcAuditLogs.Add(new GrcAuditLogEntity
        {
            TenantId = cmd.TenantId,
            EntityType = "GrcAccessRequest",
            EntityId = req.Id.ToString(),
            Action = $"STAGE_{currentStage.StageName.ToUpperInvariant()}_APPROVED",
            ActorUserId = cmd.ActorUserId,
            DetailsJson = JsonSerializer.Serialize(new { req.Status, req.CurrentStage, req.MitigatingControlId }),
            OccurredAtUtc = now
        });

        await _db.SaveChangesAsync(ct);
        return ToDetailDto(req, stages);
    }

    public async Task<AccessRequestDetailDto?> GetRequestDetailAsync(Guid tenantId, Guid requestId, CancellationToken ct = default)
    {
        var req = await _db.GrcAccessRequests.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == requestId, ct);
        if (req == null) return null;
        var stages = await _db.GrcAccessRequestStages.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.RequestId == req.Id)
            .OrderBy(s => s.StageOrder)
            .ToListAsync(ct);
        return ToDetailDto(req, stages);
    }

    public async Task<IReadOnlyList<AccessRequestDetailDto>> ListRequestsAsync(
        Guid tenantId, string? approverUserId = null, string? targetUserId = null, CancellationToken ct = default)
    {
        var query = _db.GrcAccessRequests.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted);
        if (!string.IsNullOrWhiteSpace(approverUserId))
            query = query.Where(r => r.CurrentApproverUserId == approverUserId && r.Status == "PendingApproval");
        if (!string.IsNullOrWhiteSpace(targetUserId))
            query = query.Where(r => r.TargetUserId == targetUserId);

        var reqs = await query.OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync(ct);
        var reqIds = reqs.Select(r => r.Id).ToList();
        var allStages = await _db.GrcAccessRequestStages.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && reqIds.Contains(s.RequestId))
            .OrderBy(s => s.StageOrder)
            .ToListAsync(ct);
        var stageLookup = allStages.GroupBy(s => s.RequestId).ToDictionary(g => g.Key, g => g.ToList());

        return reqs.Select(r => ToDetailDto(r, stageLookup.GetValueOrDefault(r.Id) ?? [])).ToList();
    }

    public async Task<int> EscalateOverdueApprovalsAsync(Guid tenantId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var overdue = await _db.GrcAccessRequests.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.Status == "PendingApproval" && r.SlaDueAtUtc != null && r.SlaDueAtUtc <= now)
            .ToListAsync(ct);

        foreach (var req in overdue)
        {
            var currentApprover = req.CurrentApproverUserId;
            var approverProfile = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.UserId == currentApprover, ct);
            var escalatedTo = !string.IsNullOrWhiteSpace(approverProfile?.ManagerUserId)
                ? approverProfile.ManagerUserId
                : "security_admin";

            req.CurrentApproverUserId = escalatedTo;
            req.EscalationCount++;
            req.SlaDueAtUtc = now.AddHours(_options.DefaultSlaHours);

            var stage = await _db.GrcAccessRequestStages.IgnoreQueryFilters()
                .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.RequestId == req.Id && s.StageName == req.CurrentStage && s.Decision == "Pending", ct);
            if (stage != null)
            {
                stage.DelegatedFromUserId = currentApprover;
                stage.ApproverUserId = escalatedTo;
                stage.Comments = $"SLA Escalated #{req.EscalationCount} from {currentApprover} to {escalatedTo}";
            }

            _db.GrcAuditLogs.Add(new GrcAuditLogEntity
            {
                TenantId = tenantId,
                EntityType = "GrcAccessRequest",
                EntityId = req.Id.ToString(),
                Action = "SLA_ESCALATED",
                ActorUserId = "SYSTEM_SLA_WORKER",
                DetailsJson = JsonSerializer.Serialize(new { from = currentApprover, to = escalatedTo, req.EscalationCount }),
                OccurredAtUtc = now
            });
        }

        if (overdue.Count > 0) await _db.SaveChangesAsync(ct);
        return overdue.Count;
    }

    public async Task<Guid> CreateUarCampaignAsync(Guid tenantId, string campaignCode, string name, string cycle, DateTime dueAtUtc, string createdBy, CancellationToken ct = default)
    {
        var campaign = new GrcUarCampaignEntity
        {
            TenantId = tenantId,
            CampaignCode = campaignCode,
            Name = name,
            Cycle = cycle,
            DueAtUtc = dueAtUtc,
            Status = "Open",
            CreatedBy = createdBy
        };
        _db.GrcUarCampaigns.Add(campaign);

        var activeAssignments = await _db.UserRoleAssignments.IgnoreQueryFilters()
            .Where(a => a.TenantId == tenantId && a.Status == "Active")
            .ToListAsync(ct);
        var profiles = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId && !e.IsDeleted)
            .ToDictionaryAsync(e => e.UserId, e => e.ManagerUserId ?? "admin", StringComparer.OrdinalIgnoreCase, ct);

        foreach (var a in activeAssignments)
        {
            _db.GrcUarReviewItems.Add(new GrcUarReviewItemEntity
            {
                TenantId = tenantId,
                CampaignId = campaign.Id,
                TargetUserId = a.UserId,
                RoleCode = a.CompositeRoleId,
                ReviewerUserId = profiles.GetValueOrDefault(a.UserId, "admin"),
                Decision = "Pending"
            });
        }

        await _db.SaveChangesAsync(ct);
        return campaign.Id;
    }

    public async Task SubmitUarDecisionAsync(Guid tenantId, Guid reviewItemId, string reviewerUserId, string decision, string comments = "", CancellationToken ct = default)
    {
        var item = await _db.GrcUarReviewItems.IgnoreQueryFilters()
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Id == reviewItemId, ct)
            ?? throw new KeyNotFoundException("UAR review item not found.");

        if (string.Equals(reviewerUserId, item.TargetUserId, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Maker-Checker violation: cannot recertify your own access.");

        var now = DateTime.UtcNow;
        item.Decision = decision;
        item.ReviewerUserId = reviewerUserId;
        item.DecidedAtUtc = now;
        item.Comments = comments;

        if (decision.Equals("Revoke", StringComparison.OrdinalIgnoreCase))
        {
            var assignment = await _db.UserRoleAssignments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.UserId == item.TargetUserId && a.CompositeRoleId == item.RoleCode && a.Status == "Active", ct);
            if (assignment != null)
            {
                assignment.Status = "Revoked";
                assignment.ValidToUtc = now;
                item.DeprovisionedAtUtc = now;
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> ExpireOverdueUarCampaignsAsync(Guid tenantId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var expiredCampaigns = await _db.GrcUarCampaigns.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.Status == "Open" && c.DueAtUtc <= now)
            .ToListAsync(ct);

        var revokedCount = 0;
        foreach (var c in expiredCampaigns)
        {
            c.Status = "ExpiredAutoRevoked";
            var pendingItems = await _db.GrcUarReviewItems.IgnoreQueryFilters()
                .Where(i => i.TenantId == tenantId && i.CampaignId == c.Id && i.Decision == "Pending")
                .ToListAsync(ct);

            foreach (var item in pendingItems)
            {
                item.Decision = "Revoke";
                item.DecidedAtUtc = now;
                item.Comments = "Auto-revoked on UAR campaign deadline expiry";
                var assignment = await _db.UserRoleAssignments.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.UserId == item.TargetUserId && a.CompositeRoleId == item.RoleCode && a.Status == "Active", ct);
                if (assignment != null)
                {
                    assignment.Status = "Revoked";
                    assignment.ValidToUtc = now;
                    item.DeprovisionedAtUtc = now;
                    revokedCount++;
                }
            }
        }

        if (expiredCampaigns.Count > 0) await _db.SaveChangesAsync(ct);
        return revokedCount;
    }

    public async Task<Guid> CreateFirefighterLogReviewAsync(Guid tenantId, Guid firefighterSessionId, string controllerUserId, string[] executedTCodes, string[] tableChanges, CancellationToken ct = default)
    {
        var review = new GrcFirefighterLogReviewEntity
        {
            TenantId = tenantId,
            FirefighterSessionId = firefighterSessionId,
            ControllerUserId = controllerUserId,
            ExecutedTCodesJson = JsonSerializer.Serialize(executedTCodes ?? []),
            TableChangesJson = JsonSerializer.Serialize(tableChanges ?? []),
            ReviewStatus = "PendingReview"
        };
        _db.GrcFirefighterLogReviews.Add(review);
        await _db.SaveChangesAsync(ct);
        return review.Id;
    }

    public async Task CompleteFirefighterLogReviewAsync(Guid tenantId, Guid reviewId, string controllerUserId, string reviewStatus, string comments = "", CancellationToken ct = default)
    {
        var review = await _db.GrcFirefighterLogReviews.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == reviewId, ct)
            ?? throw new KeyNotFoundException("Firefighter log review not found.");

        var session = await _db.FirefighterSessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == review.FirefighterSessionId, ct);
        if (session != null && string.Equals(session.UserId, controllerUserId, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Maker-Checker violation: Firefighter user cannot review their own session log.");

        review.ControllerUserId = controllerUserId;
        review.ReviewStatus = reviewStatus;
        review.ReviewedAtUtc = DateTime.UtcNow;
        review.Comments = comments;
        await _db.SaveChangesAsync(ct);
    }

    private async Task AutoProvisionApprovedRequestAsync(GrcAccessRequestEntity req, CancellationToken ct)
    {
        var roles = JsonSerializer.Deserialize<string[]>(req.RequestedRolesJson) ?? [];
        var isRemove = req.RequestType.Equals("RemoveRole", StringComparison.OrdinalIgnoreCase);

        foreach (var roleCode in roles)
        {
            var roleKey = roleCode.StartsWith("BRM:", StringComparison.OrdinalIgnoreCase) ? roleCode : $"BRM:{roleCode}";
            var existing = await _db.UserRoleAssignments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(a => a.TenantId == req.TenantId && a.UserId == req.TargetUserId && a.CompositeRoleId == roleKey, ct);

            if (isRemove)
            {
                if (existing != null) { existing.Status = "Revoked"; existing.ValidToUtc = DateTime.UtcNow; }
            }
            else if (existing == null)
            {
                _db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    TenantId = req.TenantId,
                    UserId = req.TargetUserId,
                    CompositeRoleId = roleKey,
                    Status = "Active",
                    AssignedBy = "GRC_AUTO_PROVISION",
                    AssignedAt = DateTime.UtcNow,
                    ValidFromUtc = req.ValidFromUtc ?? DateTime.UtcNow,
                    ValidToUtc = req.ValidToUtc
                });
            }
            else
            {
                existing.Status = "Active";
                existing.ValidFromUtc = req.ValidFromUtc ?? existing.ValidFromUtc;
                existing.ValidToUtc = req.ValidToUtc;
            }
        }
    }

    private async Task<(string Approver, string? DelegatedFrom, bool Detoured)> ResolveApproverWithDelegationAndDetourAsync(
        Guid tenantId, string? rawApprover, string requesterUserId, string targetUserId, CancellationToken ct)
    {
        var detoured = false;
        var approver = rawApprover;
        if (string.IsNullOrWhiteSpace(approver) ||
            string.Equals(approver, requesterUserId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(approver, targetUserId, StringComparison.OrdinalIgnoreCase))
        {
            approver = "security_admin";
            detoured = true;
        }

        var now = DateTime.UtcNow;
        var approverUser = await _db.AdminUsers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.UserId == approver, ct);
        if (approverUser != null)
        {
            var delegation = await _db.ApprovalDelegations.IgnoreQueryFilters()
                .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.DelegatorId == approverUser.Id
                    && d.IsActive && d.ValidFromUtc <= now && d.ValidToUtc >= now, ct);

            if (delegation != null)
            {
                var subUser = await _db.AdminUsers.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(u => u.Id == delegation.SubstituteId, ct);
                if (subUser != null &&
                    !string.Equals(subUser.UserId, requesterUserId, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(subUser.UserId, targetUserId, StringComparison.OrdinalIgnoreCase))
                {
                    return (subUser.UserId, approver, detoured);
                }
            }
        }

        return (approver, null, detoured);
    }

    private static string[] SplitCsv(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? []
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                 .Select(s => s.ToUpperInvariant()).ToArray();

    private static AccessRequestDetailDto ToDetailDto(GrcAccessRequestEntity r, List<GrcAccessRequestStageEntity> stages) =>
        new(
            r.Id, r.RequestNumber, r.RequestType, r.RequesterUserId, r.TargetUserId,
            JsonSerializer.Deserialize<string[]>(r.RequestedRolesJson) ?? [],
            JsonSerializer.Deserialize<string[]>(r.RequestedTCodesJson) ?? [],
            r.MsmpPath, r.CurrentStage, r.CurrentApproverUserId, r.Status, r.SodRiskLevel,
            JsonSerializer.Deserialize<List<SodConflictDto>>(r.SodRiskSummaryJson) ?? [],
            r.MitigatingControlId, r.QualificationStatus, r.SlaDueAtUtc, r.EscalationCount,
            r.ValidFromUtc, r.ValidToUtc,
            stages.Select(s => new AccessRequestStageDto(
                s.StageOrder, s.StageName, s.ApproverUserId, s.DelegatedFromUserId,
                s.Decision, s.Comments, s.MitigatingControlId, s.DecidedAtUtc)).ToList());
}
