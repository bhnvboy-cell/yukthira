using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class OutputDeterminationService : IOutputDeterminationService
{
    private readonly YuktiraDbContext _db;

    public OutputDeterminationService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<OutputAction>> DetermineAsync(Guid tenantId, string documentType,
        IReadOnlyDictionary<string, string> attributes, CancellationToken ct = default)
    {
        var rules = await _db.OutputRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.DocumentType == documentType && r.IsActive)
            .OrderBy(r => r.Priority).ThenBy(r => r.Name)
            .ToListAsync(ct);

        var actions = new List<OutputAction>();
        foreach (var rule in rules)
        {
            var (matched, _) = AutomationRuleService.EvaluateConditions(rule.ConditionJson, attributes);
            if (!matched) continue;
            actions.Add(new OutputAction(rule.Id, rule.Name, rule.OutputType, rule.Recipient, rule.Medium));
        }
        return actions;
    }

    public async Task<Guid> AddRuleAsync(Guid tenantId, OutputRuleDefinition rule, CancellationToken ct = default)
    {
        var entity = new OutputRuleEntity
        {
            TenantId = tenantId,
            Name = rule.Name,
            DocumentType = rule.DocumentType,
            ConditionJson = rule.ConditionJson,
            OutputType = rule.OutputType,
            Recipient = rule.Recipient,
            Medium = rule.Medium,
            Priority = rule.Priority,
            IsActive = true
        };
        _db.OutputRules.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity.Id;
    }
}
