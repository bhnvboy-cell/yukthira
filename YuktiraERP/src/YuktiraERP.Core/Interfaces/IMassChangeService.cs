namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Mass change (E13): select records, define the change, preview the diff,
/// require approval above a configurable threshold, and keep a tracked run with
/// rollback information.
/// </summary>
public interface IMassChangeService
{
    Task<MassChangePreview> PreviewAsync(Guid tenantId, MassChangeRequest request, CancellationToken ct = default);
    Task<MassChangeRunResult> ExecuteAsync(Guid tenantId, MassChangeRequest request, string actor, CancellationToken ct = default);
    Task<MassChangeRunResult> ApproveAsync(Guid tenantId, Guid runId, string actor, CancellationToken ct = default);
    Task<MassChangeRunResult> RollbackAsync(Guid tenantId, Guid runId, string actor, CancellationToken ct = default);
    Task<MassChangeRunInfo?> GetRunAsync(Guid tenantId, Guid runId, CancellationToken ct = default);
}

public class MassChangeRequest
{
    /// <summary>MaterialMaster | Customer | Vendor.</summary>
    public string EntityType { get; set; } = "";
    public List<Guid> Ids { get; set; } = new();
    public Dictionary<string, string> Changes { get; set; } = new();
}

public record MassChangeFieldDiff(string Field, string? Before, string? After);

public record MassChangeDiffRow(Guid Id, string Reference, List<MassChangeFieldDiff> Fields);

public record MassChangePreview(int Affected, List<MassChangeDiffRow> Rows);

public record MassChangeRunResult(Guid RunId, int Affected, bool RequiresApproval, string Status, string Message);

public record MassChangeRunInfo(Guid Id, string EntityType, int AffectedCount, string Status,
    string Actor, DateTime CreatedAt);
