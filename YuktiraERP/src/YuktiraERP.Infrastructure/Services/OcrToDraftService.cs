using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class OcrToDraftService : IOcrToDraftService
{
    /// <summary>Fields below this confidence are flagged for review.</summary>
    public const decimal ReviewThreshold = 0.8m;

    private readonly YuktiraDbContext _db;
    private readonly IDraftService _drafts;

    public OcrToDraftService(YuktiraDbContext db, IDraftService drafts)
    {
        _db = db;
        _drafts = drafts;
    }

    public async Task<OcrDraftResult> CreateDraftFromOcrAsync(Guid tenantId, string userId, Guid ocrId,
        CancellationToken ct = default)
    {
        var ocr = await _db.AiDocumentOcrs
            .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == ocrId, ct)
            ?? throw new InvalidOperationException($"OCR document {ocrId} not found.");

        var fields = ParseFields(ocr.ExtractedData, ocr.ConfidenceScore);
        var documentType = string.IsNullOrWhiteSpace(ocr.DocumentType) ? "OCR" : ocr.DocumentType;

        var payload = JsonSerializer.Serialize(new
        {
            sourceOcrId = ocr.Id,
            sourceFileName = ocr.FileName,
            documentType,
            overallConfidence = ocr.ConfidenceScore,
            fields
        });

        var draft = await _drafts.SaveDraftAsync(tenantId, documentType, userId,
            $"OCR draft: {ocr.FileName}", payload, ct: ct);

        return new OcrDraftResult(draft.Id, documentType, ocr.ConfidenceScore, fields, true);
    }

    /// <summary>
    /// Accepts either a flat map (field → value) or field → { value, confidence }.
    /// A flat map inherits the document's overall confidence.
    /// </summary>
    internal static List<OcrDraftField> ParseFields(string extractedDataJson, decimal overallConfidence)
    {
        var result = new List<OcrDraftField>();
        if (string.IsNullOrWhiteSpace(extractedDataJson)) return result;

        using var doc = JsonDocument.Parse(extractedDataJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;

        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var value = prop.Value.ValueKind == JsonValueKind.Object &&
                        prop.Value.TryGetProperty("value", out var v)
                ? v.ToString()
                : prop.Value.ToString();

            var confidence = prop.Value.ValueKind == JsonValueKind.Object &&
                             prop.Value.TryGetProperty("confidence", out var c) &&
                             c.TryGetDecimal(out var parsed)
                ? parsed
                : overallConfidence;

            result.Add(new OcrDraftField(prop.Name, value, confidence, confidence < ReviewThreshold));
        }

        return result;
    }
}
