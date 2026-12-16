using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ExportController : ControllerBase
{
    private readonly IExportService _exportService;

    public ExportController(IExportService exportService) => _exportService = exportService;

    private Actor GetActor()
    {
        var tenantClaim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        var tenantId = Guid.TryParse(tenantClaim, out var tenant) ? tenant : Guid.Empty;
        var userIdClaim = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var userId = Guid.TryParse(userIdClaim, out var uid) ? uid : Guid.Empty;
        var username = User.Identity?.Name ?? "anonymous";
        var roles = User.FindAll(ClaimTypes.Role)
            .Select(c => c.Value)
            .Concat(User.FindAll("role").Select(c => c.Value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new Actor(tenantId, userId, username, roles);
    }

    [HttpPost("grid")]
    public async Task<IActionResult> ExportGrid([FromBody] ExportRequest request)
    {
        var bytes = await _exportService.ExportGridAsync(
            request.Data,
            request.Format,
            request.FileName,
            GetActor(),
            request.Purpose,
            HttpContext.RequestAborted);
        var contentType = request.Format switch
        {
            ExportFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ExportFormat.Csv => "text/csv",
            ExportFormat.Pdf => "application/pdf",
            ExportFormat.Html => "text/html",
            _ => "text/plain"
        };
        var ext = request.Format.ToString().ToLower();
        return File(bytes, contentType, $"export.{ext}");
    }

    [HttpPost("document")]
    public async Task<IActionResult> GenerateDocument([FromBody] DocumentExportRequest request)
    {
        var bytes = await _exportService.GenerateDocumentAsync(
            request.TemplateCode,
            request.Data,
            request.Format,
            GetActor(),
            request.Purpose,
            HttpContext.RequestAborted);
        return File(bytes, "application/pdf", $"{request.TemplateCode}.pdf");
    }
}

public class ExportRequest
{
    public List<Dictionary<string, object>> Data { get; set; } = new();
    public ExportFormat Format { get; set; } = ExportFormat.Csv;
    public string? FileName { get; set; }
    public string Purpose { get; set; } = "export";
}

public class DocumentExportRequest
{
    public string TemplateCode { get; set; } = string.Empty;
    public Dictionary<string, object> Data { get; set; } = new();
    public string Format { get; set; } = "PDF";
    public string Purpose { get; set; } = "export";
}
