using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.MultiPortal;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class MultiPortalSuiteTests
{
    private static YuktiraDbContext CreateDb(string? name = null, ITenantContext? tenantCtx = null)
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString())
            .Options;
        return tenantCtx is null ? new YuktiraDbContext(opts) : new YuktiraDbContext(opts, tenantCtx);
    }

    private static IOptions<PortalOptions> DefaultPortalOptions() =>
        Options.Create(new PortalOptions
        {
            RootDomain = "yuktira.local",
            CookieDomain = ".yuktira.local",
            WebAuthnRpId = "yuktira.local",
            EnforceHostFencing = true
        });

    [Theory]
    [InlineData("talent.yuktira.local", "FB50", 403, "https://erp.yuktira.local")]
    [InlineData("access.yuktira.local", "FB50", 403, "https://erp.yuktira.local")]
    [InlineData("talent.yuktira.local", "GRC_ARQ", 403, "https://access.yuktira.local")]
    [InlineData("access.yuktira.local", "SF_EC", 403, "https://talent.yuktira.local")]
    [InlineData("talent.yuktira.local", "SF_EC", 200, null)]
    [InlineData("access.yuktira.local", "GRC_ARQ", 200, null)]
    [InlineData("erp.yuktira.local", "FB50", 200, null)]
    public async Task PortalHostMiddleware_EnforcesHostLevelTCodeFencing(
        string host, string tcode, int expectedStatus, string? expectedTargetPrefix)
    {
        var mw = new PortalHostMiddleware(_ => Task.CompletedTask, DefaultPortalOptions());
        var ctx = new DefaultHttpContext();
        ctx.Request.Host = new HostString(host);
        ctx.Request.Path = $"/Transactions/Engine/{tcode}";
        ctx.Response.Body = new MemoryStream();

        await mw.InvokeAsync(ctx);

        Assert.Equal(expectedStatus, ctx.Response.StatusCode);
        if (expectedTargetPrefix != null)
        {
            var redirectHeader = ctx.Response.Headers["X-Yuktira-Target-Portal"].ToString();
            Assert.StartsWith(expectedTargetPrefix, redirectHeader);
        }
    }

    [Fact]
    public async Task GrcMsmp_HighSodRisk_RoutesToPathB_RequiresMitigatingControl_AndAutoProvisions()
    {
        var tid = Guid.NewGuid();
        using var db = CreateDb();
        db.GrcBusinessRoles.AddRange(
            new GrcBusinessRoleEntity { TenantId = tid, RoleCode = "MM_BUYER", Name = "Buyer", IncludedTCodesCsv = "ME21N,ME22N", OwnerUserId = "role_owner_1" },
            new GrcBusinessRoleEntity { TenantId = tid, RoleCode = "FI_AP_CLERK", Name = "AP Clerk", IncludedTCodesCsv = "FB60,F-53", OwnerUserId = "role_owner_1" });
        db.GrcSodRules.Add(new GrcSodRuleEntity
        {
            TenantId = tid, RiskId = "SOD-P2P-001", BusinessProcess = "P2P",
            RiskName = "Create PO and Post AP Invoice", Severity = "Critical",
            FunctionACode = "CREATE_PO", FunctionATCodesCsv = "ME21N",
            FunctionBCode = "POST_AP", FunctionBTCodesCsv = "FB60", IsActive = true
        });
        db.GrcMitigatingControls.Add(new GrcMitigatingControlEntity
        {
            TenantId = tid, ControlCode = "MC-P2P-01", Name = "Monthly 3-Way Match Audit",
            OwnerUserId = "compliance_officer", IsActive = true
        });
        await db.SaveChangesAsync();

        var svc = new GrcGovernanceService(db, DefaultPortalOptions());

        // Submit request combining ME21N + FB60 -> Critical SoD -> PathB_SodRisk
        var submitted = await svc.SubmitAccessRequestAsync(new SubmitAccessRequestCommand(
            tid, "AssignRole", "requester1", "alice",
            ["MM_BUYER", "FI_AP_CLERK"], [], "Cross-functional cover", LineManagerUserId: "mgr1"));

        Assert.Equal("PathB_SodRisk", submitted.MsmpPath);
        Assert.Equal("Critical", submitted.SodRiskLevel);
        Assert.Equal("LineManager", submitted.CurrentStage);

        // Maker-Checker: requester/target cannot approve
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(tid, submitted.Id, "alice", "Approve")));

        // Stage 1: LineManager approves
        var s1 = await svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(tid, submitted.Id, "mgr1", "Approve"));
        Assert.Equal("RoleOwner", s1.CurrentStage);

        // Stage 2: RoleOwner approves
        var s2 = await svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(tid, submitted.Id, "role_owner_1", "Approve"));
        Assert.Equal("SodRiskOwner", s2.CurrentStage);

        // Stage 3: SodRiskOwner without MitigatingControlId MUST fail
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(tid, submitted.Id, "compliance_officer", "Approve")));

        // Stage 3 with valid MitigatingControlId succeeds
        var s3 = await svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(
            tid, submitted.Id, "compliance_officer", "Approve", "Mitigated", MitigatingControlId: "MC-P2P-01"));
        Assert.Equal("SecurityAdmin", s3.CurrentStage);
        Assert.Equal("MC-P2P-01", s3.MitigatingControlId);

        // Stage 4: SecurityAdmin approves -> Auto-Provisioned
        var s4 = await svc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(tid, submitted.Id, "security_admin", "Approve"));
        Assert.Equal("Provisioned", s4.Status);

        var assignedCount = await db.UserRoleAssignments.IgnoreQueryFilters()
            .CountAsync(a => a.TenantId == tid && a.UserId == "alice" && a.Status == "Active");
        Assert.Equal(2, assignedCount);
    }

    [Fact]
    public async Task IpsLifecycle_JoinerMoverLeaver_ProvisionsAndImmediatelyRevokesOnTermination()
    {
        var tid = Guid.NewGuid();
        using var db = CreateDb();
        db.GrcBusinessRoles.AddRange(
            new GrcBusinessRoleEntity { TenantId = tid, RoleCode = "ROLE_BUYER", Name = "Buyer", AutoRulePosition = "POS_BUYER", IncludedTCodesCsv = "ME21N" },
            new GrcBusinessRoleEntity { TenantId = tid, RoleCode = "ROLE_FIN_MGR", Name = "Finance Mgr", AutoRulePosition = "POS_FIN_MGR", IncludedTCodesCsv = "FB50" });
        await db.SaveChangesAsync();

        var ips = new IdentityProvisioningService(db, DefaultPortalOptions());
        var grc = new GrcGovernanceService(db, DefaultPortalOptions());
        var rules = new SfBusinessRuleEngine(db, ips, grc);
        var outbox = new OutboxService(db);
        var sf = new SuccessFactorsService(db, ips, rules, outbox);

        // 1. JOINER
        var (_, joinerProv) = await sf.HireEmployeeAsync(new HireEmployeeCommand(
            tid, "EMP-1001", "bob", "Bob Smith", "bob@yuktira.local",
            "POS_BUYER", "Specialist", "Procurement", "ORG-1", "CC-100", "Riyadh", "mgr_bob"));
        Assert.True(joinerProv.UserCreated);
        Assert.Equal(1, joinerProv.RolesAssigned);

        // Simulate active refresh session + active EAM Firefighter session
        var bobUser = await db.AdminUsers.IgnoreQueryFilters().FirstAsync(u => u.UserId == "bob");
        db.RefreshTokens.Add(new RefreshTokenEntity { UserId = bobUser.Id, TenantId = tid, Token = "tok1", ExpiresAt = DateTime.UtcNow.AddDays(1), IsRevoked = false });
        db.FirefighterSessions.Add(new FirefighterSessionEntity { TenantId = tid, UserId = "bob", GrantedBy = "admin", TicketReference = "INC-1", Reason = "Urgent", Status = "Active", ExpiresAtUtc = DateTime.UtcNow.AddHours(2) });
        await db.SaveChangesAsync();

        // 2. MOVER (position change fires SfBusinessRuleEngine onPostSave -> Mover event + default CDP)
        var (moverProv, ruleRes) = await sf.UpdateJobInfoAsync(new UpdateJobInfoCommand(
            tid, "bob", "POS_FIN_MGR", "Finance", "ORG-2", "CC-200", "Riyadh", "mgr_fin", "hr_admin"));
        Assert.NotNull(moverProv);
        Assert.NotNull(moverProv!.CreatedAccessRequestId);
        Assert.Contains("RULE_JOB_POSITION_CHANGE_MOVER", ruleRes.TriggeredRules);
        Assert.True(await db.SfDevelopmentPlans.IgnoreQueryFilters().AnyAsync(p => p.TenantId == tid && p.EmployeeUserId == "bob" && p.TargetPositionCode == "POS_FIN_MGR"));

        // 3. LEAVER (Termination immediately locks account, revokes refresh tokens, EAM sessions, roles, pending ARQ & SCIM)
        var leaverProv = await sf.TerminateEmployeeAsync(new TerminateEmployeeCommand(tid, "bob", "Resignation", "hr_admin"));
        Assert.True(leaverProv.AccountLocked);
        Assert.Equal(1, leaverProv.SessionsRevoked);
        Assert.Equal(1, leaverProv.FirefighterSessionsRevoked);
        Assert.Equal(1, leaverProv.PendingApprovalsCancelled);

        var scim = await db.ScimResources.IgnoreQueryFilters().FirstAsync(s => s.TenantId == tid && s.ExternalId == "EMP-1001");
        Assert.NotNull(scim.DeletedAtUtc);
    }

    [Fact]
    public async Task LmsQualificationGate_BlocksGrcArqUntilMandatoryCourseCompleted()
    {
        var tid = Guid.NewGuid();
        using var db = CreateDb();
        db.GrcBusinessRoles.Add(new GrcBusinessRoleEntity
        {
            TenantId = tid, RoleCode = "ROLE_GMP_QA", Name = "GMP QA Approver",
            IncludedTCodesCsv = "QA32", RequiredCourseCodesCsv = "GMP-21CFR11"
        });
        db.SfLmsCourses.Add(new SfLmsCourseEntity
        {
            TenantId = tid, CourseCode = "GMP-21CFR11", Title = "21 CFR Part 11 Compliance",
            MappedRoleCodesCsv = "ROLE_GMP_QA", GateMode = "HardBlock", IsMandatory = true, ValidityDays = 365
        });
        await db.SaveChangesAsync();

        var grc = new GrcGovernanceService(db, DefaultPortalOptions());
        var ips = new IdentityProvisioningService(db, DefaultPortalOptions());
        var rules = new SfBusinessRuleEngine(db, ips, grc);
        var sf = new SuccessFactorsService(db, ips, rules, new OutboxService(db));

        // Before completing course -> BlockedByMissingCertification
        var blocked = await grc.SubmitAccessRequestAsync(new SubmitAccessRequestCommand(
            tid, "AssignRole", "mgr1", "carol", ["ROLE_GMP_QA"], [], "QA rotation", LineManagerUserId: "mgr1"));
        Assert.Equal("BlockedByMissingCertification", blocked.QualificationStatus);
        Assert.Equal("BlockedByMissingCertification", blocked.Status);

        // Complete mandatory LMS course -> Unblocked!
        await sf.RecordCourseCompletionAsync(tid, "carol", "GMP-21CFR11", 98m);

        var allowed = await grc.SubmitAccessRequestAsync(new SubmitAccessRequestCommand(
            tid, "AssignRole", "mgr1", "carol", ["ROLE_GMP_QA"], [], "QA rotation after cert", LineManagerUserId: "mgr1"));
        Assert.Equal("Compliant", allowed.QualificationStatus);
        Assert.Equal("PendingApproval", allowed.Status);
    }

    [Fact]
    public async Task SuccessFactors_GoalWeightage100_AndNineBoxCalibration_AndCrossTenantIsolation()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var mockA = new Mock<ITenantContext>();
        mockA.SetupGet(t => t.TenantId).Returns(tenantA);
        var mockB = new Mock<ITenantContext>();
        mockB.SetupGet(t => t.TenantId).Returns(tenantB);

        using (var dbA = CreateDb(dbName, mockA.Object))
        {
            dbA.SfGoals.AddRange(
                new SfGoalEntity { TenantId = tenantA, OwnerUserId = "dana", Title = "G1", WeightagePercent = 40m, CycleYear = 2026, Status = "Draft" },
                new SfGoalEntity { TenantId = tenantA, OwnerUserId = "dana", Title = "G2", WeightagePercent = 30m, CycleYear = 2026, Status = "Draft" });
            dbA.GrcAccessRequests.Add(new GrcAccessRequestEntity { TenantId = tenantA, RequestNumber = "ARQ-TA-1", TargetUserId = "dana" });
            await dbA.SaveChangesAsync();

            var ips = new IdentityProvisioningService(dbA, DefaultPortalOptions());
            var grc = new GrcGovernanceService(dbA, DefaultPortalOptions());
            var sf = new SuccessFactorsService(dbA, ips, new SfBusinessRuleEngine(dbA, ips, grc), new OutboxService(dbA));

            // 2 goals / 70% fails rule
            var invalid = await sf.SubmitGoalPlanAsync(tenantA, "dana", 2026);
            Assert.False(invalid.IsValid);

            // Add 3rd goal reaching 100% -> passes!
            dbA.SfGoals.Add(new SfGoalEntity { TenantId = tenantA, OwnerUserId = "dana", Title = "G3", WeightagePercent = 30m, CycleYear = 2026, Status = "Draft" });
            await dbA.SaveChangesAsync();
            var valid = await sf.SubmitGoalPlanAsync(tenantA, "dana", 2026);
            Assert.True(valid.IsValid);

            // 9-Box calibration: 92 Goal + 90 Competency + High Potential -> Box 9 (Top Talent Star)
            var (_, score, cell) = await sf.SavePerformanceReviewAsync(tenantA, "dana", "2026-Annual", 4.5m, 4.6m, 4.8m, 92m, 90m, "High");
            Assert.Equal(91.20m, score);
            Assert.Equal(9, cell);
        }

        // Cross-tenant isolation: Tenant B MUST see 0 rows from Tenant A
        using (var dbB = CreateDb(dbName, mockB.Object))
        {
            Assert.Empty(await dbB.SfGoals.ToListAsync());
            Assert.Empty(await dbB.GrcAccessRequests.ToListAsync());
            Assert.Empty(await dbB.SfPerformanceReviews.ToListAsync());
        }

        // Verify PostgreSQL 18.4 RLS DDL script enforces ENABLE + FORCE ROW LEVEL SECURITY on iam_grc & hcm_sf
        var ddlPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "database", "scripts", "105_iam_grc_and_hcm_sf.sql"));
        if (File.Exists(ddlPath))
        {
            var sql = await File.ReadAllTextAsync(ddlPath);
            Assert.Contains("ENABLE ROW LEVEL SECURITY", sql);
            Assert.Contains("FORCE ROW LEVEL SECURITY", sql);
            Assert.Contains("current_setting(''app.tenant_id'', true)", sql);
            Assert.Contains("'iam_grc', 'hcm_sf'", sql);
        }
    }
}
