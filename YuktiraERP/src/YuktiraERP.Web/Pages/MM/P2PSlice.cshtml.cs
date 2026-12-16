using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.MM;

/// <summary>
/// Phase 4: First Vertical Slice workbench UI — PR → PO → GR → auto QM lot →
/// results → auto UD (Part 11 e-signature) → stock → universal journal → AP invoice.
/// </summary>
[Authorize]
public class P2PSliceModel : YuktiraPageModel
{
    private readonly IProcureToPaySliceService _slice;
    private readonly ITenantContext _tenant;

    public P2PSliceModel(IProcureToPaySliceService slice, ITenantContext tenant)
    {
        _slice = slice;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.CreateChange;

    [BindProperty] public P2PSliceRequest Input { get; set; } = new()
    {
        MaterialCode = "MAT-100",
        MaterialName = "Industrial Valve",
        VendorCode = "VEND-01",
        VendorName = "Acme Components",
        Plant = "1000",
        StorageLocation = "0001",
        Quantity = 10m,
        UnitPrice = 120m,
        BatchNumber = "B-2026-01",
        UOM = "EA",
        Currency = "INR",
        TargetMin = 95m,
        TargetMax = 105m,
        MeasuredValue = 100m,
        Reauthenticated = false
    };

    public P2PSimulateResult? Simulation { get; set; }
    public P2PSliceResult? Execution { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostSimulateAsync(CancellationToken ct)
    {
        Input.TenantId = _tenant.TenantId;
        Input.Actor = User.Identity?.Name ?? "p2p-user";
        Simulation = await _slice.SimulateAsync(Input, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostRunAsync(CancellationToken ct)
    {
        Input.TenantId = _tenant.TenantId;
        Input.Actor = User.Identity?.Name ?? "p2p-user";
        Execution = await _slice.RunAsync(Input, ct);
        return Page();
    }
}
