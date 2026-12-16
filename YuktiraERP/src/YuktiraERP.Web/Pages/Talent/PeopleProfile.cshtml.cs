using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Talent;

public class PeopleProfileModel : PageModel
{
    private readonly YuktiraDbContext _db;
    private readonly ISuccessFactorsService _sf;
    public PeopleProfileModel(YuktiraDbContext db, ISuccessFactorsService sf) { _db = db; _sf = sf; }

    public List<SfEmployeeProfileEntity> Profiles { get; set; } = [];
    public string? StatusMessage { get; set; }

    [BindProperty] public string EmployeeNumber { get; set; } = "";
    [BindProperty] public string UserId { get; set; } = "";
    [BindProperty] public string FullName { get; set; } = "";
    [BindProperty] public string Email { get; set; } = "";
    [BindProperty] public string PositionCode { get; set; } = "";
    [BindProperty] public string Department { get; set; } = "Operations";
    [BindProperty] public string WorkLocation { get; set; } = "Riyadh";
    [BindProperty] public string? ManagerUserId { get; set; }

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public async Task OnGetAsync(CancellationToken ct)
    {
        Profiles = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .Where(e => e.TenantId == TenantId && !e.IsDeleted)
            .OrderBy(e => e.EmployeeNumber).Take(100).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostHireAsync(CancellationToken ct)
    {
        var (_, prov) = await _sf.HireEmployeeAsync(new HireEmployeeCommand(
            TenantId, EmployeeNumber, UserId, FullName, Email, PositionCode, "Professional",
            Department, Department, "CC-100", WorkLocation, ManagerUserId), ct);
        StatusMessage = $"Hired {FullName} ({UserId}) — IPS Joiner executed ({prov.ScimOperation}, {prov.RolesAssigned} birthright roles assigned).";
        await OnGetAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostPromoteAsync(string targetUserId, string newPositionCode, CancellationToken ct)
    {
        var existing = await _db.SfEmployeeProfiles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == TenantId && e.UserId == targetUserId, ct);
        if (existing != null)
        {
            var (mover, rule) = await _sf.UpdateJobInfoAsync(new UpdateJobInfoCommand(
                TenantId, targetUserId, newPositionCode, existing.Department, existing.OrgUnit,
                existing.CostCenter, existing.WorkLocation, existing.ManagerUserId, User.Identity?.Name ?? "superadmin"), ct);
            StatusMessage = $"Moved {targetUserId} → {newPositionCode}. Rules triggered: {string.Join(", ", rule.TriggeredRules)}. Access Change Request: {mover?.CreatedAccessRequestId}.";
        }
        await OnGetAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostTerminateAsync(string targetUserId, CancellationToken ct)
    {
        var prov = await _sf.TerminateEmployeeAsync(new TerminateEmployeeCommand(
            TenantId, targetUserId, "Terminated via SF_EC", User.Identity?.Name ?? "superadmin"), ct);
        StatusMessage = $"Terminated {targetUserId} — Account locked, {prov.SessionsRevoked} sessions revoked, {prov.FirefighterSessionsRevoked} EAM sessions revoked, {prov.PendingApprovalsCancelled} pending ARQs cancelled.";
        await OnGetAsync(ct);
        return Page();
    }
}
