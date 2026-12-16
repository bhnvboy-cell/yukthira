namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Schema reconciliation for databases that predate the current EF model
/// (go-live accelerator). It only ADDS missing columns (with safe defaults for
/// non-nullable ones), LOOSENS NOT NULL where the model allows nulls, and
/// reports missing tables; it never drops data or tightens constraints.
/// </summary>
public interface ISchemaReconciler
{
    Task<SchemaReconcileResult> ReconcileAsync(CancellationToken ct = default);
}

public record SchemaReconcileResult(int TablesChecked, int ColumnsAdded, List<string> AddedColumns,
    List<string> MissingTables, int ConstraintsLoosened = 0, int DefaultsApplied = 0,
    List<string>? CreatedTables = null, List<string>? FailedStatements = null);
