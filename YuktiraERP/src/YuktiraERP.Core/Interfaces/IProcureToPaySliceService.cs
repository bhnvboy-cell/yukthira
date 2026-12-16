namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// First vertical slice (Phase 4): procure-to-pay with automation.
/// PR → PO → GR → auto inspection lot → results → auto usage decision →
/// stock posting → journal → AP invoice, with document-flow lineage.
/// Goods movements and journal lines post in the same transaction (Rule 3).
/// </summary>
public interface IProcureToPaySliceService
{
    Task<P2PSliceResult> RunAsync(P2PSliceRequest request, CancellationToken ct = default);

    /// <summary>
    /// Dry-run (E11): validates the journal lines and previews stock effects
    /// without persisting anything.
    /// </summary>
    Task<P2PSimulateResult> SimulateAsync(P2PSliceRequest request, CancellationToken ct = default);
}

public class P2PSliceRequest
{
    public Guid TenantId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string Plant { get; set; } = "1000";
    public string StorageLocation { get; set; } = "0001";
    public string VendorCode { get; set; } = "";
    public string VendorName { get; set; } = "";
    public decimal Quantity { get; set; } = 10m;
    public decimal UnitPrice { get; set; } = 100m;
    public string BatchNumber { get; set; } = "";
    public string UOM { get; set; } = "EA";
    public string Currency { get; set; } = "INR";

    // Inspection specification for the auto-created lot.
    public decimal TargetMin { get; set; } = 0m;
    public decimal TargetMax { get; set; } = 100m;
    public decimal MeasuredValue { get; set; } = 50m;

    public string Actor { get; set; } = "slice-user";
    /// <summary>Set true to allow the usage-decision e-signature (X5).</summary>
    public bool Reauthenticated { get; set; } = true;
}

public class P2PSliceResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public string PrNumber { get; set; } = "";
    public string PoNumber { get; set; } = "";
    public string GrnNumber { get; set; } = "";
    public string LotNumber { get; set; } = "";
    public string UdCode { get; set; } = "";
    public string JournalDocument { get; set; } = "";
    public string ApInvoiceNumber { get; set; } = "";
    public string ApJournalDocument { get; set; } = "";
    public List<P2PSliceStep> Steps { get; set; } = new();
}

public record P2PSliceStep(string Name, string Mode, string Status, string Document, string Detail);

public class P2PSimulateResult
{
    public bool IsValid { get; set; }
    public List<string> Errors { get; set; } = new();
    public decimal JournalDebit { get; set; }
    public decimal JournalCredit { get; set; }
    public List<string> Preview { get; set; } = new();
}
