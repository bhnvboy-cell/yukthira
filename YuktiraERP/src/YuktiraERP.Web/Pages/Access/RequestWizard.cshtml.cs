using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.MultiPortal;

namespace YuktiraERP.Web.Pages.Access;

public class RequestWizardModel : PageModel
{
    private readonly IGrcGovernanceService _grc;
    public RequestWizardModel(IGrcGovernanceService grc) => _grc = grc;

    [BindProperty] public string RequestType { get; set; } = "AssignRole";
    [BindProperty] public string TargetUserId { get; set; } = "";
    [BindProperty] public string RequestedRolesCsv { get; set; } = "";
    [BindProperty] public string RequestedTCodesCsv { get; set; } = "";
    [BindProperty] public string Justification { get; set; } = "";
    [BindProperty] public DateTime? ValidFromUtc { get; set; } = DateTime.UtcNow.Date;
    [BindProperty] public DateTime? ValidToUtc { get; set; }

    public string? StatusMessage { get; set; }
    public SodSimulationResult? SimulationResult { get; set; }
    public string QualificationStatus { get; set; } = "Compliant";

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public void OnGet() { }

    public async Task<IActionResult> OnPostSimulateAsync(CancellationToken ct)
    {
        var roles = Split(RequestedRolesCsv);
        var tcodes = Split(RequestedTCodesCsv);
        SimulationResult = await _grc.SimulateSodAsync(TenantId, TargetUserId, roles, tcodes, ct);
        var qual = await _grc.CheckLmsQualificationsAsync(TenantId, TargetUserId, roles, tcodes, ct);
        QualificationStatus = qual.QualificationStatus;
        return Page();
    }

    public async Task<IActionResult> OnPostSubmitAsync(CancellationToken ct)
    {
        var res = await _grc.SubmitAccessRequestAsync(new SubmitAccessRequestCommand(
            TenantId, RequestType, User.Identity?.Name ?? "superadmin", TargetUserId,
            Split(RequestedRolesCsv), Split(RequestedTCodesCsv), Justification, ValidFromUtc, ValidToUtc), ct);
        StatusMessage = $"Request {res.RequestNumber} created ({res.MsmpPath}) — Status: {res.Status}, SoD: {res.SodRiskLevel}, LMS: {res.QualificationStatus}.";
        return Page();
    }

    private static string[] Split(string? csv) =>
        string.IsNullOrWhiteSpace(csv) ? [] : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
