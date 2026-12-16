using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.MM;

/// <summary>
/// Phase 6 (E9/E15): Touch & barcode/GS1 scanner kiosk for rapid goods receipt / goods issue
/// plus output determination preview (A5).
/// </summary>
[Authorize]
public class KioskModel : YuktiraPageModel
{
    private readonly IBarcodeParserService _barcode;
    private readonly IStockLedgerService _ledger;
    private readonly IOutputDeterminationService _output;
    private readonly ITenantContext _tenant;

    public KioskModel(
        IBarcodeParserService barcode,
        IStockLedgerService ledger,
        IOutputDeterminationService output,
        ITenantContext tenant)
    {
        _barcode = barcode;
        _ledger = ledger;
        _output = output;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.Kiosk;

    [BindProperty] public string RawScan { get; set; } = "";
    [BindProperty] public string MovementType { get; set; } = "101";
    [BindProperty] public decimal Quantity { get; set; } = 1m;
    [BindProperty] public string Plant { get; set; } = "1000";
    [BindProperty] public string StorageLocation { get; set; } = "0001";

    public BarcodeParseResult? Parsed { get; set; }
    public StockMovementResult? Posted { get; set; }
    public List<OutputAction> OutputActions { get; set; } = new();
    public string? Message { get; set; }

    public void OnGet() { }

    public IActionResult OnPostParse()
    {
        if (!string.IsNullOrWhiteSpace(RawScan))
            Parsed = _barcode.Parse(RawScan.Trim());
        return Page();
    }

    public async Task<IActionResult> OnPostCommitAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(RawScan) || Quantity <= 0)
        {
            Message = "Scan a barcode and enter a positive quantity.";
            return Page();
        }

        Parsed = _barcode.Parse(RawScan.Trim());
        var materialCode = Parsed.Gtin ?? Parsed.Raw;
        var docNo = $"KIOSK-{DateTime.UtcNow:yyyyMMddHHmmss}";

        Posted = await _ledger.PostMovementAsync(new StockMovementRequest
        {
            TenantId = _tenant.TenantId,
            DocumentNumber = docNo,
            MovementNumber = $"K-{MovementType}",
            MaterialCode = materialCode,
            MaterialName = materialCode,
            MovementType = MovementType,
            Quantity = Quantity,
            Plant = Plant,
            StorageLocation = StorageLocation,
            BatchNumber = Parsed.Batch ?? "",
            Reference = docNo,
            PostedBy = User.Identity?.Name ?? "kiosk"
        }, ct);

        OutputActions = await _output.DetermineAsync(_tenant.TenantId, "GoodsMovement",
            new Dictionary<string, string> { ["MovementType"] = MovementType, ["Plant"] = Plant }, ct);

        Message = $"Posted {MovementType} for {materialCode} (qty {Quantity}). New on-hand: {Posted.StockAfter}.";
        return Page();
    }
}
