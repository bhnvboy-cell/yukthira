namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Optional natural-language entry (E17): turns free text into a DRAFT with a
/// visible summary of what was recognized. Never posts; the user reviews the
/// draft like any other.
/// </summary>
public interface INaturalLanguageEntryService
{
    Task<NaturalLanguageDraftResult> CreateDraftAsync(Guid tenantId, string userId, string text,
        CancellationToken ct = default);
}

public record NaturalLanguageDraftResult(Guid DraftId, string DocumentType, string Summary,
    Dictionary<string, string> Fields, List<string> Unrecognized);
