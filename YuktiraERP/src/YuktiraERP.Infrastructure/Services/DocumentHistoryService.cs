using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class DocumentHistoryService : IDocumentHistoryService
{
    private readonly YuktiraDbContext _db;

    public DocumentHistoryService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<DocumentHistoryEntry>> GetHistoryAsync(Guid tenantId, string documentType,
        Guid documentId, int take = 100, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(documentType))
            return new List<DocumentHistoryEntry>();

        var idText = documentId.ToString();
        var query = _db.AuditLogs.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.EntityName == documentType &&
                        (a.Description.Contains(idText) ||
                         a.NewValues.Contains(idText) ||
                         a.OldValues.Contains(idText)))
            .OrderByDescending(a => a.Timestamp)
            .Take(Math.Clamp(take, 1, 500));

        return await query
            .Select(a => new DocumentHistoryEntry(a.Timestamp, a.UserName, a.ActionType,
                a.Description, a.ModuleName))
            .ToListAsync(ct);
    }
}
