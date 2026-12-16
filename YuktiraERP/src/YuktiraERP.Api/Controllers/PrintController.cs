using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

/// <summary>
/// Server-side printing (U12): renders business documents from the export
/// engine templates. HTML is always available; PDF requires wkhtmltox.
/// </summary>
[ApiController]
[Route("api/v1/print")]
[Authorize]
public class PrintController : ControllerBase
{
    private readonly IExportService _export;

    public PrintController(IExportService export) => _export = export;

    [HttpGet("{templateCode}")]
    public async Task<IActionResult> Print(string templateCode, CancellationToken ct)
    {
        // Sample payload until the document resolver is wired to each source document.
        var data = new Dictionary<string, object>
        {
            ["DocumentNumber"] = "PREVIEW",
            ["Date"] = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            ["GeneratedBy"] = User.Identity?.Name ?? "system"
        };

        var html = await _export.RenderDocumentHtmlAsync(templateCode, data, ct);
        return Content(html, "text/html");
    }
}
