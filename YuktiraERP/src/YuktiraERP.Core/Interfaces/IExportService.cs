using YuktiraERP.Core.Dtos;

namespace YuktiraERP.Core.Interfaces;

public enum ExportFormat { Xlsx, Csv, Txt, Pdf, Html }

public interface IExportService
{
    Task<byte[]> ExportGridAsync<T>(
        List<T> data,
        ExportFormat format,
        string? fileName = null,
        Actor? actor = null,
        string purpose = "export",
        CancellationToken ct = default);

    Task<byte[]> ExportSelectedAsync<T>(
        List<T> data,
        List<string> columns,
        ExportFormat format,
        Actor? actor = null,
        string purpose = "export",
        CancellationToken ct = default);

    Task<byte[]> ExportFilteredAsync<T>(
        List<T> data,
        string filterExpression,
        ExportFormat format,
        Actor? actor = null,
        string purpose = "export",
        CancellationToken ct = default);

    Task<byte[]> GenerateDocumentAsync(
        string templateCode,
        Dictionary<string, object> data,
        string format = "PDF",
        Actor? actor = null,
        string purpose = "export",
        CancellationToken ct = default);

    /// <summary>
    /// Renders a business document template as printable HTML (U12). Always
    /// available; PDF needs the native wkhtmltox library.
    /// </summary>
    Task<string> RenderDocumentHtmlAsync(
        string templateCode,
        Dictionary<string, object> data,
        CancellationToken ct = default);
}
