using ClosedXML.Excel;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

public class ExcelPasteService : IExcelPasteService
{
    public Task<ExcelPasteResult> ParseLineItemsAsync(byte[] xlsx, IReadOnlyList<string> requiredColumns,
        CancellationToken ct = default)
    {
        var fileErrors = new List<string>();
        var rows = new List<ExcelPasteRow>();

        if (xlsx == null || xlsx.Length == 0)
        {
            fileErrors.Add("The pasted file is empty.");
            return Task.FromResult(new ExcelPasteResult(0, 0, rows, fileErrors));
        }

        using var workbook = new XLWorkbook(new MemoryStream(xlsx));
        var sheet = workbook.Worksheets.FirstOrDefault();
        if (sheet == null)
        {
            fileErrors.Add("The workbook has no worksheet.");
            return Task.FromResult(new ExcelPasteResult(0, 0, rows, fileErrors));
        }

        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        var headers = new Dictionary<int, string>();
        for (var col = 1; col <= lastColumn; col++)
        {
            var header = sheet.Cell(1, col).GetString().Trim();
            if (!string.IsNullOrEmpty(header)) headers[col] = header;
        }

        foreach (var required in requiredColumns)
        {
            if (!headers.Values.Any(h => string.Equals(h, required, StringComparison.OrdinalIgnoreCase)))
                fileErrors.Add($"Required column '{required}' is missing.");
        }
        if (fileErrors.Count > 0)
            return Task.FromResult(new ExcelPasteResult(0, 0, rows, fileErrors));

        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var rowIndex = 2; rowIndex <= lastRow; rowIndex++)
        {
            ct.ThrowIfCancellationRequested();
            var values = headers.ToDictionary(
                h => h.Value,
                h => sheet.Cell(rowIndex, h.Key).GetString().Trim(),
                StringComparer.OrdinalIgnoreCase);

            if (values.Values.All(string.IsNullOrEmpty)) continue; // skip blank lines

            var rowErrors = requiredColumns
                .Where(required => !values.TryGetValue(required, out var v) || string.IsNullOrWhiteSpace(v))
                .Select(required => $"Column '{required}' is required.")
                .ToList();

            rows.Add(new ExcelPasteRow(rowIndex, values, rowErrors));
        }

        return Task.FromResult(new ExcelPasteResult(rows.Count, rows.Count(r => r.IsValid), rows, fileErrors));
    }

    public ExcelPasteResult ParseLineItemsFromCsv(string csv, IReadOnlyList<string> requiredColumns)
    {
        var fileErrors = new List<string>();
        var rows = new List<ExcelPasteRow>();

        if (string.IsNullOrWhiteSpace(csv))
        {
            fileErrors.Add("The pasted text is empty.");
            return new ExcelPasteResult(0, 0, rows, fileErrors);
        }

        var lines = csv.Replace("\r", "").Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0) return new ExcelPasteResult(0, 0, rows, fileErrors);

        // Pasted text may be tab-separated (Excel) or comma-separated (CSV export).
        var delimiter = lines[0].Contains('\t') ? '\t' : lines[0].Contains(',') ? ',' : '\t';
        var headers = SplitLine(lines[0], delimiter);
        foreach (var required in requiredColumns)
        {
            if (!headers.Any(h => string.Equals(h, required, StringComparison.OrdinalIgnoreCase)))
                fileErrors.Add($"Required column '{required}' is missing.");
        }
        if (fileErrors.Count > 0) return new ExcelPasteResult(0, 0, rows, fileErrors);

        for (var i = 1; i < lines.Count; i++)
        {
            var cells = SplitLine(lines[i], delimiter);
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Count; c++)
                values[headers[c]] = c < cells.Count ? cells[c].Trim() : "";

            var rowErrors = requiredColumns
                .Where(required => !values.TryGetValue(required, out var v) || string.IsNullOrWhiteSpace(v))
                .Select(required => $"Column '{required}' is required.")
                .ToList();

            rows.Add(new ExcelPasteRow(i + 1, values, rowErrors));
        }

        return new ExcelPasteResult(rows.Count, rows.Count(r => r.IsValid), rows, fileErrors);
    }

    private static List<string> SplitLine(string line, char delimiter) => line.Split(delimiter).ToList();
}
