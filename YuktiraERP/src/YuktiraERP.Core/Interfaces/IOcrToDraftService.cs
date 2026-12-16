namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// OCR capture to DRAFT (E10): extracted fields with per-field confidence are
/// turned into a reviewable draft document. OCR never posts.
/// </summary>
public interface IOcrToDraftService
{
    Task<OcrDraftResult> CreateDraftFromOcrAsync(Guid tenantId, string userId, Guid ocrId,
        CancellationToken ct = default);
}

public record OcrDraftField(string Field, string Value, decimal Confidence, bool NeedsReview);

public record OcrDraftResult(Guid DraftId, string DocumentType, decimal OverallConfidence,
    List<OcrDraftField> Fields, bool Created);
