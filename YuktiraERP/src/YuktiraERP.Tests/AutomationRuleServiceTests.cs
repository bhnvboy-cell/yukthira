using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class AutomationRuleServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private sealed class RecordingHandler : IAutomationActionHandler
    {
        public string ActionType => "CreateTask";
        public List<AutomationActionContext> Calls { get; } = new();
        public bool ShouldFail { get; set; }

        public Task<AutomationActionResult> ExecuteAsync(AutomationActionContext context, CancellationToken ct = default)
        {
            Calls.Add(context);
            return Task.FromResult(ShouldFail
                ? new AutomationActionResult(false, "downstream unavailable")
                : new AutomationActionResult(true, "task created", "{\"task\":\"T-1\"}", "PurchaseOrder", "PO-1"));
        }
    }

    [Fact]
    public async Task MatchingRule_ExecutesAction_AndLogsSuccess()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler();
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantId = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "Notify on GR", "Event",
            "GoodsReceipt.Posted", "{\"movementType\":\"101\"}", "CreateTask", "{}"));

        var result = await svc.EvaluateAsync(tenantId, "GoodsReceipt.Posted",
            new Dictionary<string, string> { ["movementType"] = "101", ["material"] = "MAT-1" });

        Assert.Equal(1, result.MatchedRules);
        Assert.Equal(1, result.Executed);
        Assert.Single(handler.Calls);
        var log = await db.AutomationLogs.SingleAsync();
        Assert.Equal("Success", log.Status);
        Assert.Equal("PurchaseOrder", log.DocumentType);
    }

    [Fact]
    public async Task ConditionMismatch_SkipsAndLogs()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler();
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantId = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "Only 101", "Event",
            "GoodsReceipt.Posted", "{\"movementType\":\"101\"}", "CreateTask", "{}"));

        var result = await svc.EvaluateAsync(tenantId, "GoodsReceipt.Posted",
            new Dictionary<string, string> { ["movementType"] = "201" });

        Assert.Equal(0, result.MatchedRules);
        Assert.Equal(1, result.Skipped);
        Assert.Empty(handler.Calls);
        var log = await db.AutomationLogs.SingleAsync();
        Assert.Equal("Skipped", log.Status);
    }

    [Fact]
    public async Task DryRunOnly_DoesNotExecute_ButLogs()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler();
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantId = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "Preview", "Event",
            "Evt", "{}", "CreateTask", "{}", DryRunOnly: true));

        var result = await svc.EvaluateAsync(tenantId, "Evt", new Dictionary<string, string>());

        Assert.Empty(handler.Calls);
        Assert.Equal(1, result.Skipped);
        Assert.Equal("DryRun", (await db.AutomationLogs.SingleAsync()).Status);
    }

    [Fact]
    public async Task HandlerFailure_LogsFailedWithError()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler { ShouldFail = true };
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantId = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "Fail", "Event",
            "Evt", "{}", "CreateTask", "{}"));

        var result = await svc.EvaluateAsync(tenantId, "Evt", new Dictionary<string, string>());

        Assert.Equal(1, result.Failed);
        var log = await db.AutomationLogs.SingleAsync();
        Assert.Equal("Failed", log.Status);
        Assert.Contains("downstream unavailable", log.ErrorMessage);
    }

    [Fact]
    public async Task MissingHandler_LogsFailed()
    {
        using var db = CreateDb();
        var svc = new AutomationRuleService(db, Array.Empty<IAutomationActionHandler>());
        var tenantId = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "No handler", "Event",
            "Evt", "{}", "UnknownAction", "{}"));

        var result = await svc.EvaluateAsync(tenantId, "Evt", new Dictionary<string, string>());

        Assert.Equal(1, result.Failed);
        Assert.Contains("No handler", (await db.AutomationLogs.SingleAsync()).ErrorMessage);
    }

    [Fact]
    public async Task InactiveRule_IsNotEvaluated()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler();
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantId = Guid.NewGuid();

        var ruleId = await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantId, "R", "Event",
            "Evt", "{}", "CreateTask", "{}"));
        await svc.SetActiveAsync(tenantId, ruleId, false);

        var result = await svc.EvaluateAsync(tenantId, "Evt", new Dictionary<string, string>());

        Assert.Equal(0, result.MatchedRules);
        Assert.Empty(handler.Calls);
        Assert.Empty(await db.AutomationLogs.ToListAsync());
    }

    [Fact]
    public async Task Logs_AreFilterableByDocument_AndTenantIsolated()
    {
        using var db = CreateDb();
        var handler = new RecordingHandler();
        var svc = new AutomationRuleService(db, new[] { handler });
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.CreateRuleAsync(new AutomationRuleDefinition(tenantA, "A", "Event", "Evt", "{}", "CreateTask", "{}"));
        await svc.EvaluateAsync(tenantA, "Evt", new Dictionary<string, string>());

        var logs = await svc.GetLogsAsync(tenantA, documentType: "PurchaseOrder", documentId: "PO-1");
        Assert.Single(logs);
        Assert.Empty(await svc.GetLogsAsync(tenantB));
    }

    [Fact]
    public void EvaluateConditions_EmptyMatchesEverything_AndReportsFailures()
    {
        var payload = new Dictionary<string, string> { ["plant"] = "1000" };

        var (ok, _) = AutomationRuleService.EvaluateConditions("{}", payload);
        Assert.True(ok);

        var (ok2, trace) = AutomationRuleService.EvaluateConditions("{\"plant\":\"2000\"}", payload);
        Assert.False(ok2);
        Assert.Contains("plant", trace);
    }
}
