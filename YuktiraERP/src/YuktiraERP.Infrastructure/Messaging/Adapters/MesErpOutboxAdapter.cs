using System.Text.Json;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Messaging.Adapters;

/// <summary>
/// Bridges MES shop-floor outbox events into core ERP append-only stock ledger movements (Phase 2 D3 + Phase 7 MES→ERP bridge).
/// Handles <c>mes.erp.confirmation</c> (101 GR), <c>mes.erp.consumption</c> (261 GI), and <c>mes.erp.scrap</c> (551 GI).
/// Replay-safe via StockLedgerService idempotency on (TenantId, DocumentNumber = MessageId, MovementNumber).
/// </summary>
public class MesErpOutboxAdapter : IOutboxEventAdapter
{
    public const string ConfirmationEvent = "mes.erp.confirmation";
    public const string ConsumptionEvent = "mes.erp.consumption";
    public const string ScrapEvent = "mes.erp.scrap";

    private readonly IStockLedgerService _stockLedger;

    public MesErpOutboxAdapter(IStockLedgerService stockLedger) => _stockLedger = stockLedger;

    public bool CanHandle(string eventType) =>
        string.Equals(eventType, ConfirmationEvent, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(eventType, ConsumptionEvent, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(eventType, ScrapEvent, StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(message.PayloadJson) ? "{}" : message.PayloadJson);
        var root = doc.RootElement;

        var materialCode = GetString(root, "materialCode");
        var qty = root.TryGetProperty("quantity", out var qEl) && qEl.TryGetDecimal(out var q) ? q : 0m;
        if (string.IsNullOrWhiteSpace(materialCode) || qty <= 0m)
            return;

        var movementType = message.EventType.ToLowerInvariant() switch
        {
            ConfirmationEvent => "101",
            ConsumptionEvent => "261",
            ScrapEvent => "551",
            _ => "261"
        };

        var request = new StockMovementRequest
        {
            TenantId = message.TenantId ?? Guid.Empty,
            DocumentNumber = message.MessageId.ToString("N"),
            MovementNumber = $"MES-{movementType}",
            MaterialCode = materialCode,
            MaterialName = GetString(root, "materialName", materialCode),
            MovementType = movementType,
            Quantity = qty,
            Plant = GetString(root, "plant", "1000"),
            StorageLocation = GetString(root, "storageLocation", "0001"),
            BatchNumber = GetString(root, "batchNumber"),
            UOM = GetString(root, "uom", "EA"),
            Reference = GetString(root, "productionOrderNumber", message.EventType),
            PostedBy = GetString(root, "operatorId", "mes-outbox")
        };

        await _stockLedger.PostMovementAsync(request, ct);
    }

    private static string GetString(JsonElement root, string name, string fallback = "") =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(el.GetString())
            ? el.GetString()!
            : fallback;
}
