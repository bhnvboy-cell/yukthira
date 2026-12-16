using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class AutomationRuleService : IAutomationRuleService
{
    private readonly YuktiraDbContext _db;
    private readonly IEnumerable<IAutomationActionHandler> _handlers;

    public AutomationRuleService(YuktiraDbContext db, IEnumerable<IAutomationActionHandler> handlers)
    {
        _db = db;
        _handlers = handlers;
    }

    public async Task<AutomationRuleResult> EvaluateAsync(Guid tenantId, string triggerKey,
        IReadOnlyDictionary<string, string> payload, string actor = "SYSTEM", CancellationToken ct = default)
    {
        var inputJson = JsonSerializer.Serialize(payload);
        var rules = await _db.AutomationRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.TriggerKey == triggerKey && r.IsActive)
            .OrderBy(r => r.Priority).ThenBy(r => r.Name)
            .ToListAsync(ct);

        var traces = new List<AutomationTrace>();
        int matched = 0, executed = 0, skipped = 0, failed = 0;

        foreach (var rule in rules)
        {
            var (conditionsMet, conditionTrace) = EvaluateConditions(rule.ConditionJson, payload);
            if (!conditionsMet)
            {
                skipped++;
                traces.Add(new AutomationTrace(rule.Id, rule.Name, false, "Skipped",
                    "Conditions not met.", conditionTrace));
                await LogAsync(tenantId, rule, triggerKey, inputJson, "{}", "Skipped", "", "", "", 0, actor, ct);
                continue;
            }

            matched++;
            var handler = _handlers.FirstOrDefault(h =>
                string.Equals(h.ActionType, rule.ActionType, StringComparison.OrdinalIgnoreCase));
            if (handler == null)
            {
                failed++;
                traces.Add(new AutomationTrace(rule.Id, rule.Name, true, "Failed",
                    $"No handler registered for action '{rule.ActionType}'.", conditionTrace));
                await LogAsync(tenantId, rule, triggerKey, inputJson, "{}", "Failed",
                    $"No handler for action '{rule.ActionType}'.", "", "", 0, actor, ct);
                continue;
            }

            if (rule.DryRunOnly)
            {
                skipped++;
                traces.Add(new AutomationTrace(rule.Id, rule.Name, true, "DryRun",
                    "Rule is dry-run only; action not executed.", conditionTrace));
                await LogAsync(tenantId, rule, triggerKey, inputJson, "{}", "DryRun", "", "", "", 0, actor, ct);
                continue;
            }

            var sw = Stopwatch.StartNew();
            try
            {
                var context = new AutomationActionContext(tenantId, rule.Id, rule.Name, payload,
                    rule.ActionConfigJson, rule.DryRunOnly, actor);
                var result = await handler.ExecuteAsync(context, ct);
                sw.Stop();

                if (result.Success)
                {
                    executed++;
                    traces.Add(new AutomationTrace(rule.Id, rule.Name, true, "Success", result.Message, conditionTrace));
                    await LogAsync(tenantId, rule, triggerKey, inputJson, result.ResultJson, "Success", "",
                        result.DocumentType, result.DocumentId, sw.ElapsedMilliseconds, actor, ct);
                }
                else
                {
                    failed++;
                    traces.Add(new AutomationTrace(rule.Id, rule.Name, true, "Failed", result.Message, conditionTrace));
                    await LogAsync(tenantId, rule, triggerKey, inputJson, result.ResultJson, "Failed", result.Message,
                        result.DocumentType, result.DocumentId, sw.ElapsedMilliseconds, actor, ct);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                failed++;
                traces.Add(new AutomationTrace(rule.Id, rule.Name, true, "Failed", ex.Message, conditionTrace));
                await LogAsync(tenantId, rule, triggerKey, inputJson, "{}", "Failed", ex.Message, "", "",
                    sw.ElapsedMilliseconds, actor, ct);
            }
        }

        return new AutomationRuleResult(matched, executed, skipped, failed, traces);
    }

    public async Task<List<AutomationLogEntry>> GetLogsAsync(Guid tenantId, string? documentType = null,
        string? documentId = null, Guid? ruleId = null, int take = 100)
    {
        var query = _db.AutomationLogs.AsNoTracking().Where(l => l.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(documentType)) query = query.Where(l => l.DocumentType == documentType);
        if (!string.IsNullOrWhiteSpace(documentId)) query = query.Where(l => l.DocumentId == documentId);
        if (ruleId.HasValue) query = query.Where(l => l.RuleId == ruleId.Value);

        return await query
            .OrderByDescending(l => l.ExecutedAtUtc)
            .Take(Math.Clamp(take, 1, 1000))
            .Select(l => new AutomationLogEntry(l.Id, l.RuleId, l.RuleName, l.TriggerKey, l.InputJson,
                l.ResultJson, l.Status, l.ErrorMessage, l.DocumentType, l.DocumentId, l.ExecutedAtUtc,
                l.DurationMs, l.Actor))
            .ToListAsync();
    }

    public async Task<Guid> CreateRuleAsync(AutomationRuleDefinition definition)
    {
        ValidateJson(definition.ConditionJson);
        ValidateJson(definition.ActionConfigJson);

        var entity = new AutomationRuleEntity
        {
            TenantId = definition.TenantId,
            Name = definition.Name,
            TriggerType = definition.TriggerType,
            TriggerKey = definition.TriggerKey,
            ConditionJson = definition.ConditionJson,
            ActionType = definition.ActionType,
            ActionConfigJson = definition.ActionConfigJson,
            DryRunOnly = definition.DryRunOnly,
            Priority = definition.Priority,
            IsActive = true
        };
        _db.AutomationRules.Add(entity);
        await _db.SaveChangesAsync();
        return entity.Id;
    }

    public async Task<bool> SetActiveAsync(Guid tenantId, Guid ruleId, bool active)
    {
        var rule = await _db.AutomationRules.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == ruleId);
        if (rule == null) return false;
        rule.IsActive = active;
        rule.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    /// <summary>
    /// Flat JSON conditions: every key must equal the payload value (case-insensitive
    /// key, ordinal value). Empty object matches everything.
    /// </summary>
    internal static (bool Matched, string Trace) EvaluateConditions(string conditionJson,
        IReadOnlyDictionary<string, string> payload)
    {
        if (string.IsNullOrWhiteSpace(conditionJson) || conditionJson.Trim() == "{}")
            return (true, "No conditions.");

        Dictionary<string, string>? conditions;
        try
        {
            conditions = JsonSerializer.Deserialize<Dictionary<string, string>>(conditionJson);
        }
        catch (JsonException)
        {
            return (false, "Condition JSON is invalid.");
        }

        if (conditions == null || conditions.Count == 0)
            return (true, "No conditions.");

        var failures = new List<string>();
        foreach (var (key, expected) in conditions)
        {
            var found = payload.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));
            if (found.Value == null || !string.Equals(found.Value, expected, StringComparison.Ordinal))
                failures.Add($"{key}: expected '{expected}', got '{(found.Value ?? "<missing>")}'");
        }

        return failures.Count == 0
            ? (true, $"All {conditions.Count} condition(s) met.")
            : (false, string.Join("; ", failures));
    }

    private async Task LogAsync(Guid tenantId, AutomationRuleEntity rule, string triggerKey, string inputJson,
        string resultJson, string status, string error, string documentType, string documentId,
        long durationMs, string actor, CancellationToken ct)
    {
        _db.AutomationLogs.Add(new AutomationLogEntity
        {
            TenantId = tenantId,
            RuleId = rule.Id,
            RuleName = rule.Name,
            TriggerKey = triggerKey,
            InputJson = inputJson,
            ResultJson = resultJson,
            Status = status,
            ErrorMessage = error,
            DocumentType = documentType,
            DocumentId = documentId,
            ExecutedAtUtc = DateTime.UtcNow,
            DurationMs = durationMs,
            Actor = actor
        });
        await _db.SaveChangesAsync(ct);
    }

    private static void ValidateJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try { JsonDocument.Parse(json); }
        catch (JsonException ex) { throw new ArgumentException($"Invalid JSON: {ex.Message}", ex); }
    }
}
