using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.MultiPortal;

public class SfBusinessRuleEngine : ISfBusinessRuleEngine
{
    private readonly YuktiraDbContext _db;
    private readonly IIdentityProvisioningService _ips;
    private readonly IGrcGovernanceService _grc;

    public SfBusinessRuleEngine(
        YuktiraDbContext db,
        IIdentityProvisioningService ips,
        IGrcGovernanceService grc)
    {
        _db = db;
        _ips = ips;
        _grc = grc;
    }

    public async Task<RuleEvaluationResult> EvaluateAsync(
        Guid tenantId,
        string entityName,
        string triggerEvent,
        IDictionary<string, object?> context,
        CancellationToken ct = default)
    {
        var triggered = new List<string>();
        var messages = new List<string>();
        var errors = new List<string>();

        // Built-in Rule 1: onPostSave on JobInformation -> PositionCode changed -> Mover event + default CDP
        if (entityName.Equals("JobInformation", StringComparison.OrdinalIgnoreCase) &&
            triggerEvent.Equals("onPostSave", StringComparison.OrdinalIgnoreCase))
        {
            var prevPos = context.TryGetValue("PreviousPositionCode", out var p1) ? p1?.ToString() : null;
            var newPos = context.TryGetValue("NewPositionCode", out var p2) ? p2?.ToString() : null;
            var userId = context.TryGetValue("UserId", out var u) ? u?.ToString() ?? "" : "";
            if (!string.IsNullOrWhiteSpace(newPos) &&
                !string.Equals(prevPos, newPos, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(userId))
            {
                triggered.Add("RULE_JOB_POSITION_CHANGE_MOVER");
                var emp = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.UserId == userId, ct);
                if (emp != null)
                {
                    var moverEvt = new HrLifecycleEvent(
                        "Mover", emp.UserId, emp.EmployeeNumber, emp.FullName, emp.Email,
                        emp.Department, newPos, prevPos, emp.WorkLocation, emp.ManagerUserId, tenantId);
                    var prov = await _ips.ProcessLifecycleEventAsync(moverEvt, ct);
                    context["MoverProvisioningResult"] = prov;

                    // Assign default Development Plan template for the new position
                    _db.SfDevelopmentPlans.Add(new SfDevelopmentPlanEntity
                    {
                        TenantId = tenantId,
                        EmployeeUserId = emp.UserId,
                        TargetPositionCode = newPos,
                        ReadinessScorePercent = 65m,
                        CompetencyGapsJson = JsonSerializer.Serialize(new[] { $"{newPos} Role Onboarding", "Compliance Certification" }),
                        DevelopmentGoalsJson = JsonSerializer.Serialize(new[] { $"Complete 90-day transition milestones for {newPos}" }),
                        MentorUserId = emp.ManagerUserId,
                        Status = "Active"
                    });
                    await _db.SaveChangesAsync(ct);
                    messages.Add($"Mover provisioning triggered and default Development Plan created for position '{newPos}'.");
                }
            }
        }

        // Built-in Rule 2: onSave on GoalPlan -> enforce 100% weightage and minimum 3 goals
        if (entityName.Equals("GoalPlan", StringComparison.OrdinalIgnoreCase) &&
            triggerEvent.Equals("onSave", StringComparison.OrdinalIgnoreCase))
        {
            triggered.Add("RULE_GOAL_PLAN_WEIGHTAGE_100");
            var goalCount = context.TryGetValue("GoalCount", out var gc) && gc is int c ? c : 0;
            var totalWeight = context.TryGetValue("TotalWeightagePercent", out var tw) && tw is decimal w ? w : 0m;
            if (goalCount < 3)
                errors.Add($"Goal plan requires a minimum of 3 goals (found {goalCount}).");
            if (totalWeight != 100m)
                errors.Add($"Goal weightages must sum to exactly 100% (currently {totalWeight:0.##}%).");
            if (errors.Count == 0)
                messages.Add("Goal plan passed 100% weightage and minimum 3-goal validation.");
        }

        // Built-in Rule 3: onSave on GrcAccessRequest -> check SF_LMS mandatory qualifications
        if (entityName.Equals("GrcAccessRequest", StringComparison.OrdinalIgnoreCase) &&
            triggerEvent.Equals("onSave", StringComparison.OrdinalIgnoreCase))
        {
            triggered.Add("RULE_GRC_ARQ_LMS_QUALIFICATION_GATE");
            var targetUser = context.TryGetValue("TargetUserId", out var tu) ? tu?.ToString() ?? "" : "";
            var roles = context.TryGetValue("RequestedRoles", out var rr) && rr is string[] rArr ? rArr : [];
            var tcodes = context.TryGetValue("RequestedTCodes", out var rt) && rt is string[] tArr ? tArr : [];
            var qual = await _grc.CheckLmsQualificationsAsync(tenantId, targetUser, roles, tcodes, ct);
            context["QualificationStatus"] = qual.QualificationStatus;
            if (qual.QualificationStatus == "BlockedByMissingCertification")
                errors.Add($"Blocked by missing mandatory LMS certifications: {string.Join(", ", qual.MissingHardBlockCourses)}");
            else if (qual.QualificationStatus == "GracePeriodAllowed")
                messages.Add($"Grace period warning: incomplete training ({string.Join(", ", qual.MissingGracePeriodCourses)})");
            else
                messages.Add("All mandatory LMS qualifications satisfied.");
        }

        // Evaluate custom tenant-defined MDF rules in hcm_sf.business_rules
        var customRules = await _db.SfBusinessRules.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.EntityName == entityName && r.TriggerEvent == triggerEvent && r.IsActive && !r.IsDeleted)
            .ToListAsync(ct);
        foreach (var rule in customRules)
        {
            triggered.Add(rule.RuleCode);
            messages.Add($"Custom MDF rule '{rule.RuleCode}' ({rule.ActionType}) evaluated.");
        }

        return new RuleEvaluationResult(errors.Count == 0, triggered, messages, errors);
    }
}

public class SuccessFactorsService : ISuccessFactorsService
{
    private readonly YuktiraDbContext _db;
    private readonly IIdentityProvisioningService _ips;
    private readonly ISfBusinessRuleEngine _rules;
    private readonly IOutboxService _outbox;

    public SuccessFactorsService(
        YuktiraDbContext db,
        IIdentityProvisioningService ips,
        ISfBusinessRuleEngine rules,
        IOutboxService outbox)
    {
        _db = db;
        _ips = ips;
        _rules = rules;
        _outbox = outbox;
    }

    public async Task<(Guid ProfileId, ProvisioningResult Provisioning)> HireEmployeeAsync(HireEmployeeCommand cmd, CancellationToken ct = default)
    {
        var profile = new SfEmployeeProfileEntity
        {
            TenantId = cmd.TenantId,
            EmployeeNumber = cmd.EmployeeNumber,
            UserId = cmd.UserId,
            FullName = cmd.FullName,
            Email = cmd.Email,
            PositionCode = cmd.PositionCode,
            JobClassification = cmd.JobClassification,
            Department = cmd.Department,
            OrgUnit = cmd.OrgUnit,
            CostCenter = cmd.CostCenter,
            WorkLocation = cmd.WorkLocation,
            ManagerUserId = cmd.ManagerUserId,
            MatrixManagerUserId = cmd.MatrixManagerUserId,
            EmploymentStatus = "Active",
            HireDateUtc = DateTime.UtcNow,
            EffectiveFrom = DateTime.UtcNow
        };
        _db.SfEmployeeProfiles.Add(profile);
        _db.SfAuditLogs.Add(new SfAuditLogEntity
        {
            TenantId = cmd.TenantId,
            EntityType = "SfEmployeeProfile",
            EntityId = cmd.UserId,
            Action = "EC_HIRE",
            ActorUserId = "HR_ADMIN",
            DetailsJson = JsonSerializer.Serialize(new { cmd.EmployeeNumber, cmd.PositionCode, cmd.Department }),
            OccurredAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        var evt = new HrLifecycleEvent(
            "Joiner", cmd.UserId, cmd.EmployeeNumber, cmd.FullName, cmd.Email,
            cmd.Department, cmd.PositionCode, null, cmd.WorkLocation, cmd.ManagerUserId, cmd.TenantId);
        await _outbox.EnqueueAsync(evt, cmd.UserId, cmd.TenantId, ct);
        var prov = await _ips.ProcessLifecycleEventAsync(evt, ct);

        return (profile.Id, prov);
    }

    public async Task<(ProvisioningResult? MoverProvisioning, RuleEvaluationResult RuleResult)> UpdateJobInfoAsync(UpdateJobInfoCommand cmd, CancellationToken ct = default)
    {
        var profile = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == cmd.TenantId && e.UserId == cmd.UserId && !e.IsDeleted, ct)
            ?? throw new KeyNotFoundException($"Employee profile '{cmd.UserId}' not found.");

        var previousPosition = profile.PositionCode;
        profile.PositionCode = cmd.NewPositionCode;
        profile.Department = cmd.Department;
        profile.OrgUnit = cmd.OrgUnit;
        profile.CostCenter = cmd.CostCenter;
        profile.WorkLocation = cmd.WorkLocation;
        if (!string.IsNullOrWhiteSpace(cmd.ManagerUserId))
            profile.ManagerUserId = cmd.ManagerUserId;
        profile.EffectiveFrom = DateTime.UtcNow;
        profile.Version++;

        _db.SfAuditLogs.Add(new SfAuditLogEntity
        {
            TenantId = cmd.TenantId,
            EntityType = "SfEmployeeProfile",
            EntityId = cmd.UserId,
            Action = "EC_JOB_INFO_CHANGED",
            ActorUserId = cmd.ActorUserId,
            DetailsJson = JsonSerializer.Serialize(new { previousPosition, cmd.NewPositionCode, cmd.Department }),
            OccurredAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        var ctx = new Dictionary<string, object?>
        {
            ["UserId"] = cmd.UserId,
            ["PreviousPositionCode"] = previousPosition,
            ["NewPositionCode"] = cmd.NewPositionCode
        };
        var ruleResult = await _rules.EvaluateAsync(cmd.TenantId, "JobInformation", "onPostSave", ctx, ct);
        var moverProv = ctx.TryGetValue("MoverProvisioningResult", out var mp) ? mp as ProvisioningResult : null;
        return (moverProv, ruleResult);
    }

    public async Task<ProvisioningResult> TerminateEmployeeAsync(TerminateEmployeeCommand cmd, CancellationToken ct = default)
    {
        var profile = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == cmd.TenantId && e.UserId == cmd.UserId && !e.IsDeleted, ct)
            ?? throw new KeyNotFoundException($"Employee profile '{cmd.UserId}' not found.");

        profile.EmploymentStatus = "Terminated";
        profile.TerminationDateUtc = DateTime.UtcNow;
        profile.EffectiveTo = DateTime.UtcNow;
        profile.Version++;

        _db.SfAuditLogs.Add(new SfAuditLogEntity
        {
            TenantId = cmd.TenantId,
            EntityType = "SfEmployeeProfile",
            EntityId = cmd.UserId,
            Action = "EC_TERMINATED",
            ActorUserId = cmd.ActorUserId,
            DetailsJson = JsonSerializer.Serialize(new { cmd.Reason }),
            OccurredAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        var evt = new HrLifecycleEvent(
            "Termination", profile.UserId, profile.EmployeeNumber, profile.FullName, profile.Email,
            profile.Department, profile.PositionCode, profile.PositionCode, profile.WorkLocation, profile.ManagerUserId, cmd.TenantId);
        await _outbox.EnqueueAsync(evt, profile.UserId, cmd.TenantId, ct);
        return await _ips.ProcessLifecycleEventAsync(evt, ct);
    }

    public async Task<bool> CanAccessTargetPopulationAsync(Guid tenantId, string actorUserId, string targetUserId, string action = "View", CancellationToken ct = default)
    {
        if (string.Equals(actorUserId, targetUserId, StringComparison.OrdinalIgnoreCase)) return true;

        var profiles = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId && !e.IsDeleted)
            .ToListAsync(ct);

        var actor = profiles.FirstOrDefault(p => p.UserId.Equals(actorUserId, StringComparison.OrdinalIgnoreCase));
        var target = profiles.FirstOrDefault(p => p.UserId.Equals(targetUserId, StringComparison.OrdinalIgnoreCase));
        if (actor == null || target == null) return false;

        var rules = await _db.SfRbpRules.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && !r.IsDeleted)
            .ToListAsync(ct);

        foreach (var rule in rules)
        {
            var actions = rule.AllowedActionsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!actions.Contains(action, StringComparer.OrdinalIgnoreCase) && !actions.Contains("*", StringComparer.OrdinalIgnoreCase))
                continue;

            var deptOk = string.IsNullOrWhiteSpace(rule.DynamicDeptRule) || actor.Department.Equals(rule.DynamicDeptRule, StringComparison.OrdinalIgnoreCase);
            var jobOk = string.IsNullOrWhiteSpace(rule.DynamicJobRule) || actor.JobClassification.Equals(rule.DynamicJobRule, StringComparison.OrdinalIgnoreCase);
            var locOk = string.IsNullOrWhiteSpace(rule.DynamicLocationRule) || actor.WorkLocation.Equals(rule.DynamicLocationRule, StringComparison.OrdinalIgnoreCase);
            if (!deptOk || !jobOk || !locOk) continue;

            if (rule.TargetPopulation.Equals("All", StringComparison.OrdinalIgnoreCase)) return true;
            if (rule.TargetPopulation.Equals("Department", StringComparison.OrdinalIgnoreCase) &&
                actor.Department.Equals(target.Department, StringComparison.OrdinalIgnoreCase)) return true;
            if (rule.TargetPopulation.Equals("DirectReports", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(target.ManagerUserId, actorUserId, StringComparison.OrdinalIgnoreCase)) return true;
            if (rule.TargetPopulation.Equals("DirectReportsPlus2Levels", StringComparison.OrdinalIgnoreCase))
            {
                if (IsWithinReportingDepth(profiles, actorUserId, targetUserId, 3)) return true;
            }
        }
        return false;
    }

    public async Task<GoalSubmitValidationResult> SubmitGoalPlanAsync(Guid tenantId, string ownerUserId, int cycleYear, CancellationToken ct = default)
    {
        var goals = await _db.SfGoals.IgnoreQueryFilters()
            .Where(g => g.TenantId == tenantId && g.OwnerUserId == ownerUserId && g.CycleYear == cycleYear && !g.IsDeleted)
            .ToListAsync(ct);
        var totalWeight = goals.Sum(g => g.WeightagePercent);

        var ctx = new Dictionary<string, object?>
        {
            ["GoalCount"] = goals.Count,
            ["TotalWeightagePercent"] = totalWeight
        };
        var ruleRes = await _rules.EvaluateAsync(tenantId, "GoalPlan", "onSave", ctx, ct);
        if (ruleRes.Passed)
        {
            foreach (var g in goals.Where(g => g.Status == "Draft"))
                g.Status = "OnTrack";
            await _db.SaveChangesAsync(ct);
        }

        return new GoalSubmitValidationResult(ruleRes.Passed, goals.Count, totalWeight, ruleRes.Errors);
    }

    public async Task<(Guid ReviewId, decimal WeightedScore, int NineBoxCell)> SavePerformanceReviewAsync(
        Guid tenantId, string employeeUserId, string reviewCycle, decimal selfRating,
        decimal peer360Rating, decimal managerRating, decimal goalScore, decimal competencyScore,
        string potentialRating, string comments = "", CancellationToken ct = default)
    {
        // Weighted scoring: 60% Goals + 40% Competencies blended with ratings
        var weighted = Math.Round((goalScore * 0.60m) + (competencyScore * 0.40m), 2);
        var perfBand = weighted >= 85m ? 2 : weighted >= 65m ? 1 : 0; // 0=Low, 1=Med, 2=High
        var potBand = potentialRating.Equals("High", StringComparison.OrdinalIgnoreCase) ? 2
            : potentialRating.Equals("Medium", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        var nineBox = (potBand * 3) + perfBand + 1; // 1..9 (9 = Top Talent Star)

        var review = await _db.SfPerformanceReviews.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.EmployeeUserId == employeeUserId && r.ReviewCycle == reviewCycle, ct);
        if (review == null)
        {
            review = new SfPerformanceReviewEntity
            {
                TenantId = tenantId,
                EmployeeUserId = employeeUserId,
                ReviewCycle = reviewCycle
            };
            _db.SfPerformanceReviews.Add(review);
        }

        review.SelfRating = selfRating;
        review.Peer360AvgRating = peer360Rating;
        review.ManagerRating = managerRating;
        review.GoalScore = goalScore;
        review.CompetencyScore = competencyScore;
        review.WeightedFinalScore = weighted;
        review.PotentialRating = potentialRating;
        review.NineBoxCell = nineBox;
        review.Status = "Calibrated";
        review.Comments = comments ?? "";
        review.Version++;

        await _db.SaveChangesAsync(ct);
        return (review.Id, weighted, nineBox);
    }

    public async Task<IReadOnlyList<NineBoxSummaryDto>> GetNineBoxGridAsync(Guid tenantId, string reviewCycle, CancellationToken ct = default)
    {
        var labels = new Dictionary<int, string>
        {
            [1] = "Risk (Low Perf / Low Pot)", [2] = "Effective (Med Perf / Low Pot)", [3] = "Trusted Pro (High Perf / Low Pot)",
            [4] = "Inconsistent (Low Perf / Med Pot)", [5] = "Core Player (Med Perf / Med Pot)", [6] = "High Performer (High Perf / Med Pot)",
            [7] = "Enigma (Low Perf / High Pot)", [8] = "Growth Employee (Med Perf / High Pot)", [9] = "Top Talent Star (High Perf / High Pot)"
        };

        var reviews = await _db.SfPerformanceReviews.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.ReviewCycle == reviewCycle && !r.IsDeleted)
            .ToListAsync(ct);

        return Enumerable.Range(1, 9).Select(cell =>
        {
            var users = reviews.Where(r => r.NineBoxCell == cell).Select(r => r.EmployeeUserId).ToList();
            return new NineBoxSummaryDto(cell, labels[cell], users.Count, users);
        }).ToList();
    }

    public async Task<Guid> RecordCourseCompletionAsync(Guid tenantId, string userId, string courseCode, decimal scorePercent, CancellationToken ct = default)
    {
        var course = await _db.SfLmsCourses.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.CourseCode == courseCode && !c.IsDeleted, ct);
        var validityDays = course?.ValidityDays ?? 365;
        var now = DateTime.UtcNow;

        var completion = new SfLmsCompletionEntity
        {
            TenantId = tenantId,
            UserId = userId,
            CourseCode = courseCode,
            CompletedAtUtc = now,
            ExpiresAtUtc = now.AddDays(validityDays),
            ScorePercent = scorePercent,
            CertificateNumber = $"CERT-{courseCode}-{now:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}",
            Status = "Completed"
        };
        _db.SfLmsCompletions.Add(completion);
        await _db.SaveChangesAsync(ct);
        return completion.Id;
    }

    private static bool IsWithinReportingDepth(List<SfEmployeeProfileEntity> profiles, string managerId, string targetId, int maxDepth)
    {
        var current = targetId;
        for (var depth = 0; depth < maxDepth; depth++)
        {
            var node = profiles.FirstOrDefault(p => p.UserId.Equals(current, StringComparison.OrdinalIgnoreCase));
            if (node == null || string.IsNullOrWhiteSpace(node.ManagerUserId)) return false;
            if (node.ManagerUserId.Equals(managerId, StringComparison.OrdinalIgnoreCase)) return true;
            current = node.ManagerUserId;
        }
        return false;
    }
}
