using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.Admin;

/// <summary>Phase 8 (X8): Migration Cockpit — Stage CSV, Dry-Run Reconciliation, Commit, and Rollback.</summary>
[Authorize(Policy = "AdminOrAbove")]
public class MigrationCockpitModel : YuktiraPageModel
{
    private readonly IMigrationCockpitService _cockpit;
    private readonly ITenantContext _tenant;

    public MigrationCockpitModel(IMigrationCockpitService cockpit, ITenantContext tenant)
    {
        _cockpit = cockpit;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.Run;

    [BindProperty] public string ObjectType { get; set; } = "Material";
    [BindProperty] public string SourceFileName { get; set; } = "materials.csv";
    [BindProperty] public string CsvText { get; set; } = "Code,Name,Price\nMAT-900,Demo Bearing,45.00";
    [BindProperty] public string MappingJson { get; set; } = "{\"Code\":\"Code\",\"Name\":\"Name\",\"Price\":\"Price\"}";
    [BindProperty] public Guid? LoadId { get; set; }

    public MigrationLoadInfo? LoadInfo { get; set; }
    public MigrationReconciliation? Reconciliation { get; set; }
    public MigrationCommitResult? CommitResult { get; set; }
    public string? Message { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostStageAsync(CancellationToken ct)
    {
        var mapping = JsonSerializer.Deserialize<Dictionary<string, string>>(string.IsNullOrWhiteSpace(MappingJson) ? "{}" : MappingJson)
                      ?? new Dictionary<string, string>();
        LoadInfo = await _cockpit.StageAsync(_tenant.TenantId, ObjectType, SourceFileName, CsvText, mapping, User.Identity?.Name ?? "admin", ct);
        LoadId = LoadInfo.Id;
        Reconciliation = await _cockpit.DryRunAsync(_tenant.TenantId, LoadInfo.Id, ct);
        Message = $"Staged {LoadInfo.StagedRows} row(s) ({LoadInfo.ValidRows} valid, {LoadInfo.ErrorRows} errors).";
        return Page();
    }

    public async Task<IActionResult> OnPostCommitAsync(CancellationToken ct)
    {
        if (!LoadId.HasValue) return Page();
        CommitResult = await _cockpit.CommitAsync(_tenant.TenantId, LoadId.Value, User.Identity?.Name ?? "admin", ct);
        LoadInfo = await _cockpit.GetLoadAsync(_tenant.TenantId, LoadId.Value, ct);
        Reconciliation = CommitResult.Reconciliation;
        Message = CommitResult.Success ? "Migration committed cleanly." : "Migration commit blocked.";
        return Page();
    }

    public async Task<IActionResult> OnPostRollbackAsync(CancellationToken ct)
    {
        if (!LoadId.HasValue) return Page();
        CommitResult = await _cockpit.RollbackAsync(_tenant.TenantId, LoadId.Value, User.Identity?.Name ?? "admin", ct);
        LoadInfo = await _cockpit.GetLoadAsync(_tenant.TenantId, LoadId.Value, ct);
        Reconciliation = CommitResult.Reconciliation;
        Message = CommitResult.Success ? "Migration rolled back." : "Rollback failed.";
        return Page();
    }
}
