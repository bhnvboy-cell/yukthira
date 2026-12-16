using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class SuggestionService : ISuggestionService
{
    private readonly YuktiraDbContext _db;

    public SuggestionService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<EntrySuggestion>> SuggestGlAccountAsync(Guid tenantId, string documentType,
        string? materialCode = null, int top = 3, CancellationToken ct = default)
    {
        var query = _db.UniversalJournals.AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.AccountCode != "");
        if (!string.IsNullOrWhiteSpace(documentType))
            query = query.Where(j => j.DocumentType == documentType);
        if (!string.IsNullOrWhiteSpace(materialCode))
            query = query.Where(j => j.MaterialCode == materialCode);

        var rows = await query.Select(j => j.AccountCode).ToListAsync(ct);
        return Rank(rows, "GL account", "top", "history of posted lines", Math.Clamp(top, 1, 10));
    }

    public async Task<List<EntrySuggestion>> SuggestPartnerAsync(Guid tenantId, string? materialCode = null,
        int top = 3, CancellationToken ct = default)
    {
        var query = _db.PurchaseOrders.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.VendorName != "");
        var rows = await query.Select(p => p.VendorName).ToListAsync(ct);
        return Rank(rows, "Partner", "top", "history of purchase orders", Math.Clamp(top, 1, 10));
    }

    public async Task LogDecisionAsync(Guid tenantId, string userId, string context, string field,
        string suggestedValue, string chosenValue, CancellationToken ct = default)
    {
        var accepted = string.Equals(suggestedValue, chosenValue, StringComparison.OrdinalIgnoreCase);
        _db.AuditLogs.Add(new AuditLogEntity
        {
            TenantId = tenantId,
            UserName = userId,
            ModuleName = "Entry",
            EntityName = context,
            ActionType = "SUGGESTION_DECISION",
            Description = $"{(accepted ? "Accepted" : "Overrode")} suggestion for {field}: suggested '{suggestedValue}', chose '{chosenValue}'",
            NewValues = $"{{\"field\":\"{field}\",\"suggested\":\"{suggestedValue}\",\"chosen\":\"{chosenValue}\",\"accepted\":{accepted.ToString().ToLowerInvariant()}}}",
            Timestamp = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    private static List<EntrySuggestion> Rank(List<string> values, string field, string dimension, string basis, int top)
    {
        var total = values.Count;
        if (total == 0) return new List<EntrySuggestion>();

        return values
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => new EntrySuggestion(field, g.Key,
                Math.Round((decimal)g.Count() / total, 4), $"{g.Count()}/{total} {basis}"))
            .OrderByDescending(s => s.Confidence)
            .ThenBy(s => s.Value)
            .Take(top)
            .ToList();
    }
}
