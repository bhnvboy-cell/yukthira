namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Output determination (A5): decides which outputs (print, e-mail, EDI) a
/// document produces, from configurable rules with priority and conditions.
/// </summary>
public interface IOutputDeterminationService
{
    Task<List<OutputAction>> DetermineAsync(Guid tenantId, string documentType,
        IReadOnlyDictionary<string, string> attributes, CancellationToken ct = default);

    Task<Guid> AddRuleAsync(Guid tenantId, OutputRuleDefinition rule, CancellationToken ct = default);
}

public record OutputRuleDefinition(string Name, string DocumentType, string ConditionJson,
    string OutputType, string Recipient, string Medium = "PRINT", int Priority = 100);

public record OutputAction(Guid RuleId, string RuleName, string OutputType, string Recipient, string Medium);
