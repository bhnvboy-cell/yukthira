using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.Admin;

/// <summary>Phase 8 (X7): Go-Live Setup Wizard & Country Template applicator.</summary>
[Authorize(Policy = "AdminOrAbove")]
public class SetupWizardModel : YuktiraPageModel
{
    private readonly ISetupWizardService _setup;
    private readonly ITenantContext _tenant;

    public SetupWizardModel(ISetupWizardService setup, ITenantContext tenant)
    {
        _setup = setup;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.Configuration;
    public static readonly string[] SupportedCountries = { "IN", "SA", "US", "DE", "AE", "GB" };

    [BindProperty] public string CountryCode { get; set; } = "IN";
    public SetupChecklist? Checklist { get; set; }
    public SetupApplyResult? ApplyResult { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
        => Checklist = await _setup.GetChecklistAsync(_tenant.TenantId, CountryCode, ct);

    public async Task<IActionResult> OnPostApplyAsync(CancellationToken ct)
    {
        ApplyResult = await _setup.ApplyCountryTemplateAsync(_tenant.TenantId, CountryCode, ct);
        Checklist = await _setup.GetChecklistAsync(_tenant.TenantId, CountryCode, ct);
        return Page();
    }
}
