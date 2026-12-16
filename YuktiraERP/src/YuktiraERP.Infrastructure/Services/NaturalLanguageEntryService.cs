using System.Text.Json;
using System.Text.RegularExpressions;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// Deterministic rule-based extraction. It only recognizes explicit patterns
/// and reports everything else as unrecognized instead of guessing.
/// </summary>
public class NaturalLanguageEntryService : INaturalLanguageEntryService
{
    private static readonly Regex MaterialRegex = new(@"\b(MAT-\d+|[A-Z]{2,4}-\d{3,})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex QuantityRegex = new(@"(?:qty|quantity|menge|كمية)\s*[:=]?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PriceRegex = new(@"(?:@|price|preis|سعر|at)\s*[:=]?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VendorRegex = new(@"(?:from|vendor|supplier|lieferant|من)\s+([A-Za-z0-9&\-\. ]{2,60})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly IDraftService _drafts;

    public NaturalLanguageEntryService(IDraftService drafts)
    {
        _drafts = drafts;
    }

    public async Task<NaturalLanguageDraftResult> CreateDraftAsync(Guid tenantId, string userId, string text,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Entry text is required.", nameof(text));

        var documentType = DetectDocumentType(text);
        var fields = new Dictionary<string, string>();
        var unrecognized = new List<string>();

        var material = MaterialRegex.Match(text);
        if (material.Success) fields["Material"] = material.Value.ToUpperInvariant();
        else unrecognized.Add("material");

        var qty = QuantityRegex.Match(text);
        if (qty.Success) fields["Quantity"] = qty.Groups[1].Value;
        else unrecognized.Add("quantity");

        var price = PriceRegex.Match(text);
        if (price.Success) fields["UnitPrice"] = price.Groups[1].Value;

        var vendor = VendorRegex.Match(text);
        if (vendor.Success)
        {
            var name = vendor.Groups[1].Value.Trim();
            // Stop at the next recognized token.
            var cut = name.IndexOf(" qty", StringComparison.OrdinalIgnoreCase);
            if (cut > 0) name = name[..cut].Trim();
            fields["Vendor"] = name;
        }

        var summary = fields.Count == 0
            ? "Nothing recognized; draft contains the raw text only."
            : $"Draft {documentType}: " + string.Join(", ", fields.Select(f => $"{f.Key}={f.Value}")) +
              ". DRAFT ONLY - review before posting.";

        var payload = JsonSerializer.Serialize(new
        {
            rawText = text,
            documentType,
            fields,
            unrecognized,
            note = "Created by natural-language entry. Never auto-posted."
        });

        var draft = await _drafts.SaveDraftAsync(tenantId, documentType, userId,
            $"NL draft: {text[..Math.Min(60, text.Length)]}", payload, ct: ct);

        return new NaturalLanguageDraftResult(draft.Id, documentType, summary, fields, unrecognized);
    }

    private static string DetectDocumentType(string text)
    {
        var t = text.ToLowerInvariant();
        if (t.Contains("purchase order") || t.Contains("po ") || t.Contains("أمر شراء")) return "PurchaseOrder";
        if (t.Contains("sales order") || t.Contains("so ") || t.Contains("أمر بيع")) return "SalesOrder";
        if (t.Contains("invoice") || t.Contains("فاتورة")) return "Invoice";
        if (t.Contains("goods receipt") || t.Contains("gr ") || t.Contains("إيصال")) return "GoodsReceipt";
        return "General";
    }
}
