namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Migration cockpit (X8): staged loads for masters with a column mapping,
/// dry-run, reconciliation (old totals equal new totals) and rollback.
/// </summary>
public interface IMigrationCockpitService
{
    /// <summary>
    /// Stages CSV rows for an object type. Mapping is target field → source column
    /// (e.g. Code → Material). Rows are validated; nothing is written to target tables.
    /// </summary>
    Task<MigrationLoadInfo> StageAsync(Guid tenantId, string objectType, string sourceFileName,
        string csvText, Dictionary<string, string> mapping, string actor, CancellationToken ct = default);

    /// <summary>Read-only reconciliation: inserts, updates, errors and projected totals.</summary>
    Task<MigrationReconciliation> DryRunAsync(Guid tenantId, Guid loadId, CancellationToken ct = default);

    /// <summary>Upserts the staged rows by business key and stores rollback information.</summary>
    Task<MigrationCommitResult> CommitAsync(Guid tenantId, Guid loadId, string actor, CancellationToken ct = default);

    /// <summary>Deletes created rows and restores updated rows from the rollback snapshot.</summary>
    Task<MigrationCommitResult> RollbackAsync(Guid tenantId, Guid loadId, string actor, CancellationToken ct = default);

    Task<MigrationLoadInfo?> GetLoadAsync(Guid tenantId, Guid loadId, CancellationToken ct = default);
}

public record MigrationLoadInfo(Guid Id, string ObjectType, int StagedRows, int ValidRows, int ErrorRows,
    string Status, decimal TotalSourceValue);

public record MigrationReconciliation(int Inserts, int Updates, int Errors, decimal SourceValue,
    decimal ExistingValue, decimal ProjectedValue, bool IsBalanced, List<string> Messages);

public record MigrationCommitResult(bool Success, Guid LoadId, string Status, MigrationReconciliation Reconciliation);
