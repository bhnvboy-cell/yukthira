namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Excel paste and line-item upload (E6): parses xlsx/csv into rows with
/// row-level validation against the required columns, so a document can accept
/// pasted line items only when every row is valid.
/// </summary>
public interface IExcelPasteService
{
    Task<ExcelPasteResult> ParseLineItemsAsync(byte[] xlsx, IReadOnlyList<string> requiredColumns,
        CancellationToken ct = default);

    ExcelPasteResult ParseLineItemsFromCsv(string csv, IReadOnlyList<string> requiredColumns);
}

public record ExcelPasteRow(int RowNumber, Dictionary<string, string> Values, List<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

public record ExcelPasteResult(int TotalRows, int ValidRows, List<ExcelPasteRow> Rows, List<string> FileErrors)
{
    public bool IsValid => FileErrors.Count == 0 && Rows.Count > 0 && Rows.All(r => r.IsValid);
}
