namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Entry suggestions (E16): predicts GL account, partner, tax code and cost
/// center from history with a confidence value. Suggestions are never applied
/// automatically, and accept/override decisions are logged.
/// </summary>
public interface ISuggestionService
{
    Task<List<EntrySuggestion>> SuggestGlAccountAsync(Guid tenantId, string documentType,
        string? materialCode = null, int top = 3, CancellationToken ct = default);

    Task<List<EntrySuggestion>> SuggestPartnerAsync(Guid tenantId, string? materialCode = null,
        int top = 3, CancellationToken ct = default);

    /// <summary>Logs whether a suggestion was accepted or overridden (audited, never blocks).</summary>
    Task LogDecisionAsync(Guid tenantId, string userId, string context, string field,
        string suggestedValue, string chosenValue, CancellationToken ct = default);
}

public record EntrySuggestion(string Field, string Value, decimal Confidence, string Basis);
