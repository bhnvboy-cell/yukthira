namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Auto-action rule engine (A6) with a full application log (A8). Rules are
/// configured per tenant (trigger, conditions, action, dry-run, priority) and
/// every evaluation is logged with trigger, rule, inputs, result and errors so
/// the object page can answer "why did this happen".
/// </summary>
public interface IAutomationRuleService
{
    Task<AutomationRuleResult> EvaluateAsync(Guid tenantId, string triggerKey,
        IReadOnlyDictionary<string, string> payload, string actor = "SYSTEM", CancellationToken ct = default);

    Task<List<AutomationLogEntry>> GetLogsAsync(Guid tenantId, string? documentType = null,
        string? documentId = null, Guid? ruleId = null, int take = 100);

    Task<Guid> CreateRuleAsync(AutomationRuleDefinition definition);

    Task<bool> SetActiveAsync(Guid tenantId, Guid ruleId, bool active);
}

/// <summary>Action executed by the rule engine. Register one per action type.</summary>
public interface IAutomationActionHandler
{
    string ActionType { get; }
    Task<AutomationActionResult> ExecuteAsync(AutomationActionContext context, CancellationToken ct = default);
}

public record AutomationActionContext(Guid TenantId, Guid RuleId, string RuleName,
    IReadOnlyDictionary<string, string> Payload, string ConfigJson, bool IsDryRun, string Actor);

public record AutomationActionResult(bool Success, string Message, string ResultJson = "{}",
    string DocumentType = "", string DocumentId = "");

public record AutomationRuleDefinition(Guid TenantId, string Name, string TriggerType, string TriggerKey,
    string ConditionJson, string ActionType, string ActionConfigJson, bool DryRunOnly = false, int Priority = 100);

public record AutomationTrace(Guid RuleId, string RuleName, bool ConditionsMatched, string Status,
    string Message, string ConditionTrace);

public record AutomationRuleResult(int MatchedRules, int Executed, int Skipped, int Failed,
    List<AutomationTrace> Traces);

public record AutomationLogEntry(Guid Id, Guid RuleId, string RuleName, string TriggerKey, string InputJson,
    string ResultJson, string Status, string ErrorMessage, string DocumentType, string DocumentId,
    DateTime ExecutedAtUtc, long DurationMs, string Actor);
