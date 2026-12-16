namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Document change history (U6): who changed, approved or posted a document,
/// read from the append-only audit log.
/// </summary>
public interface IDocumentHistoryService
{
    Task<List<DocumentHistoryEntry>> GetHistoryAsync(Guid tenantId, string documentType, Guid documentId,
        int take = 100, CancellationToken ct = default);
}

public record DocumentHistoryEntry(DateTime Timestamp, string UserName, string ActionType,
    string Description, string Module);
