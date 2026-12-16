using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Endpoints;

public static class MultiPortalEndpoints
{
    private static Guid ResolveTenant(HttpContext http)
    {
        var claim = http.User?.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var id) ? id : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    private static string ResolveActor(HttpContext http) =>
        http.User?.Identity?.Name ?? "superadmin";

    public static void MapMultiPortalEndpoints(this WebApplication app)
    {
        // =====================================================================
        // SAP GRC / Cloud IAG API Group (/api/grc/*) -> access.<root-domain>
        // =====================================================================
        var grc = app.MapGroup("/api/grc").RequireAuthorization();

        grc.MapPost("/requests", async (SubmitAccessRequestBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.SubmitAccessRequestAsync(new SubmitAccessRequestCommand(
                ResolveTenant(http), body.RequestType ?? "AssignRole", ResolveActor(http),
                body.TargetUserId, body.RequestedRoles ?? [], body.RequestedTCodes ?? [],
                body.Justification ?? "", body.ValidFromUtc, body.ValidToUtc, body.LineManagerUserId), ct);
            return Results.Ok(res);
        }).WithMetadata(new RequiresTCodeAttribute("GRC_ARQ"));

        grc.MapGet("/requests", async (string? approver, string? target, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
            Results.Ok(await svc.ListRequestsAsync(ResolveTenant(http), approver, target, ct)))
            .WithMetadata(new RequiresTCodeAttribute("GRC_TRK"));

        grc.MapGet("/requests/{id:guid}", async (Guid id, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            var detail = await svc.GetRequestDetailAsync(ResolveTenant(http), id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).WithMetadata(new RequiresTCodeAttribute("GRC_TRK"));

        grc.MapPost("/requests/{id:guid}/decide", async (Guid id, ApprovalDecisionBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            var res = await svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(
                ResolveTenant(http), id, ResolveActor(http), body.Decision,
                body.Comments ?? "", body.MitigatingControlId, body.ForwardToUserId), ct);
            return Results.Ok(res);
        }).WithMetadata(new RequiresTCodeAttribute("GRC_INB"));

        grc.MapPost("/sod/simulate", async (SodSimulateBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
            Results.Ok(await svc.SimulateSodAsync(ResolveTenant(http), body.TargetUserId, body.RequestedRoles ?? [], body.RequestedTCodes ?? [], ct)))
            .WithMetadata(new RequiresTCodeAttribute("GRC_SOD"));

        grc.MapGet("/sod/rules", async (YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var tid = ResolveTenant(http);
            return Results.Ok(await db.GrcSodRules.IgnoreQueryFilters().Where(r => r.TenantId == tid && !r.IsDeleted).ToListAsync(ct));
        }).WithMetadata(new RequiresTCodeAttribute("GRC_SOD"));

        grc.MapPost("/sod/rules", async (GrcSodRuleEntity rule, YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            rule.TenantId = ResolveTenant(http);
            db.GrcSodRules.Add(rule);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/grc/sod/rules/{rule.Id}", rule);
        }).WithMetadata(new RequiresTCodeAttribute("GRC_SOD"));

        grc.MapGet("/brm/roles", async (YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var tid = ResolveTenant(http);
            return Results.Ok(await db.GrcBusinessRoles.IgnoreQueryFilters().Where(r => r.TenantId == tid && !r.IsDeleted).ToListAsync(ct));
        }).WithMetadata(new RequiresTCodeAttribute("GRC_BRM"));

        grc.MapPost("/brm/roles", async (GrcBusinessRoleEntity role, YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            role.TenantId = ResolveTenant(http);
            db.GrcBusinessRoles.Add(role);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/grc/brm/roles/{role.Id}", role);
        }).WithMetadata(new RequiresTCodeAttribute("GRC_BRM"));

        grc.MapPost("/uar/campaigns", async (CreateUarCampaignBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            var id = await svc.CreateUarCampaignAsync(ResolveTenant(http), body.CampaignCode, body.Name, body.Cycle ?? "Quarterly", body.DueAtUtc, ResolveActor(http), ct);
            return Results.Ok(new { campaignId = id });
        }).WithMetadata(new RequiresTCodeAttribute("GRC_UAR"));

        grc.MapPost("/uar/items/{itemId:guid}/decide", async (Guid itemId, UarDecisionBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            await svc.SubmitUarDecisionAsync(ResolveTenant(http), itemId, ResolveActor(http), body.Decision, body.Comments ?? "", ct);
            return Results.Ok(new { itemId, body.Decision });
        }).WithMetadata(new RequiresTCodeAttribute("GRC_UAR"));

        grc.MapPost("/eam/log-reviews", async (CreateFfLogReviewBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            var id = await svc.CreateFirefighterLogReviewAsync(ResolveTenant(http), body.FirefighterSessionId, body.ControllerUserId, body.ExecutedTCodes ?? [], body.TableChanges ?? [], ct);
            return Results.Ok(new { reviewId = id });
        }).WithMetadata(new RequiresTCodeAttribute("GRC_EAM"));

        grc.MapPost("/eam/log-reviews/{reviewId:guid}/complete", async (Guid reviewId, CompleteFfLogReviewBody body, IGrcGovernanceService svc, HttpContext http, CancellationToken ct) =>
        {
            await svc.CompleteFirefighterLogReviewAsync(ResolveTenant(http), reviewId, ResolveActor(http), body.ReviewStatus, body.Comments ?? "", ct);
            return Results.Ok(new { reviewId, body.ReviewStatus });
        }).WithMetadata(new RequiresTCodeAttribute("GRC_EAM"));

        // =====================================================================
        // SAP SuccessFactors API Group (/api/talent/*) -> talent.<root-domain>
        // =====================================================================
        var talent = app.MapGroup("/api/talent").RequireAuthorization();

        talent.MapGet("/ec/profiles", async (YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var tid = ResolveTenant(http);
            return Results.Ok(await db.SfEmployeeProfiles.IgnoreQueryFilters().Where(e => e.TenantId == tid && !e.IsDeleted).ToListAsync(ct));
        }).WithMetadata(new RequiresTCodeAttribute("SF_EC"));

        talent.MapPost("/ec/hire", async (HireEmployeeBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
        {
            var (profileId, prov) = await svc.HireEmployeeAsync(new HireEmployeeCommand(
                ResolveTenant(http), body.EmployeeNumber, body.UserId, body.FullName, body.Email,
                body.PositionCode, body.JobClassification ?? "", body.Department ?? "", body.OrgUnit ?? "",
                body.CostCenter ?? "", body.WorkLocation ?? "", body.ManagerUserId, body.MatrixManagerUserId), ct);
            return Results.Ok(new { profileId, provisioning = prov });
        }).WithMetadata(new RequiresTCodeAttribute("SF_EC"));

        talent.MapPost("/ec/job-info", async (UpdateJobInfoBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
        {
            var (mover, rule) = await svc.UpdateJobInfoAsync(new UpdateJobInfoCommand(
                ResolveTenant(http), body.UserId, body.NewPositionCode, body.Department ?? "",
                body.OrgUnit ?? "", body.CostCenter ?? "", body.WorkLocation ?? "", body.ManagerUserId, ResolveActor(http)), ct);
            return Results.Ok(new { moverProvisioning = mover, ruleEvaluation = rule });
        }).WithMetadata(new RequiresTCodeAttribute("SF_EC"));

        talent.MapPost("/ec/terminate", async (TerminateBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
            Results.Ok(await svc.TerminateEmployeeAsync(new TerminateEmployeeCommand(ResolveTenant(http), body.UserId, body.Reason ?? "", ResolveActor(http)), ct)))
            .WithMetadata(new RequiresTCodeAttribute("SF_EC"));

        talent.MapGet("/goals", async (string? owner, int? year, YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var tid = ResolveTenant(http);
            var q = db.SfGoals.IgnoreQueryFilters().Where(g => g.TenantId == tid && !g.IsDeleted);
            if (!string.IsNullOrWhiteSpace(owner)) q = q.Where(g => g.OwnerUserId == owner);
            if (year.HasValue) q = q.Where(g => g.CycleYear == year.Value);
            return Results.Ok(await q.ToListAsync(ct));
        }).WithMetadata(new RequiresTCodeAttribute("SF_GM"));

        talent.MapPost("/goals/submit", async (SubmitGoalPlanBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
            Results.Ok(await svc.SubmitGoalPlanAsync(ResolveTenant(http), body.OwnerUserId ?? ResolveActor(http), body.CycleYear, ct)))
            .WithMetadata(new RequiresTCodeAttribute("SF_GM"));

        talent.MapPost("/performance/reviews", async (SavePerfReviewBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
        {
            var (id, score, cell) = await svc.SavePerformanceReviewAsync(
                ResolveTenant(http), body.EmployeeUserId, body.ReviewCycle ?? "2026-Annual",
                body.SelfRating, body.Peer360Rating, body.ManagerRating, body.GoalScore, body.CompetencyScore,
                body.PotentialRating ?? "Medium", body.Comments ?? "", ct);
            return Results.Ok(new { reviewId = id, weightedFinalScore = score, nineBoxCell = cell });
        }).WithMetadata(new RequiresTCodeAttribute("SF_PM"));

        talent.MapGet("/performance/nine-box/{cycle}", async (string cycle, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
            Results.Ok(await svc.GetNineBoxGridAsync(ResolveTenant(http), cycle, ct)))
            .WithMetadata(new RequiresTCodeAttribute("SF_PM"));

        talent.MapPost("/lms/completions", async (LmsCompletionBody body, ISuccessFactorsService svc, HttpContext http, CancellationToken ct) =>
        {
            var id = await svc.RecordCourseCompletionAsync(ResolveTenant(http), body.UserId, body.CourseCode, body.ScorePercent, ct);
            return Results.Ok(new { completionId = id });
        }).WithMetadata(new RequiresTCodeAttribute("SF_LMS"));

        talent.MapGet("/succession", async (YuktiraDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var tid = ResolveTenant(http);
            return Results.Ok(await db.SfSuccessionPlans.IgnoreQueryFilters().Where(s => s.TenantId == tid && !s.IsDeleted).ToListAsync(ct));
        }).WithMetadata(new RequiresTCodeAttribute("SF_SCM"));
    }

    public record SubmitAccessRequestBody(string? RequestType, string TargetUserId, string[]? RequestedRoles, string[]? RequestedTCodes, string? Justification, DateTime? ValidFromUtc, DateTime? ValidToUtc, string? LineManagerUserId);
    public record ApprovalDecisionBody(string Decision, string? Comments, string? MitigatingControlId, string? ForwardToUserId);
    public record SodSimulateBody(string TargetUserId, string[]? RequestedRoles, string[]? RequestedTCodes);
    public record CreateUarCampaignBody(string CampaignCode, string Name, string? Cycle, DateTime DueAtUtc);
    public record UarDecisionBody(string Decision, string? Comments);
    public record CreateFfLogReviewBody(Guid FirefighterSessionId, string ControllerUserId, string[]? ExecutedTCodes, string[]? TableChanges);
    public record CompleteFfLogReviewBody(string ReviewStatus, string? Comments);
    public record HireEmployeeBody(string EmployeeNumber, string UserId, string FullName, string Email, string PositionCode, string? JobClassification, string? Department, string? OrgUnit, string? CostCenter, string? WorkLocation, string? ManagerUserId, string? MatrixManagerUserId);
    public record UpdateJobInfoBody(string UserId, string NewPositionCode, string? Department, string? OrgUnit, string? CostCenter, string? WorkLocation, string? ManagerUserId);
    public record TerminateBody(string UserId, string? Reason);
    public record SubmitGoalPlanBody(string? OwnerUserId, int CycleYear);
    public record SavePerfReviewBody(string EmployeeUserId, string? ReviewCycle, decimal SelfRating, decimal Peer360Rating, decimal ManagerRating, decimal GoalScore, decimal CompetencyScore, string? PotentialRating, string? Comments);
    public record LmsCompletionBody(string UserId, string CourseCode, decimal ScorePercent);
}
