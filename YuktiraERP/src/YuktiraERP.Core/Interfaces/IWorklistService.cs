namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Launchpad worklist / inbox (U7): aggregates items that need attention across
/// modules (approvals, exceptions, failed automation, number ranges near
/// exhaustion, overdue inspection lots, open purchase orders).
/// </summary>
public interface IWorklistService
{
    Task<WorklistSummary> GetWorklistAsync(Guid tenantId, DateTime? asOfUtc = null,
        CancellationToken ct = default);
}

public record WorklistItem(string Category, string Title, string Reference, string Severity, int Count);

public record WorklistSummary(IReadOnlyList<WorklistItem> Items, DateTime AsOfUtc)
{
    public int TotalCount => Items.Sum(i => i.Count);
}
