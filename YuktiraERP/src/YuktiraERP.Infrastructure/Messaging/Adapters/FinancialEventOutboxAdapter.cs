using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Messaging.Adapters;

/// <summary>
/// Feeds the append-only FinancialEventStream from the canonical outbox (Phase 2 D3 / D-004).
/// Handles event types starting with <c>financial.event.</c> or <c>fi.journal.</c>.
/// Replay-safe via CorrelationId = MessageId.
/// </summary>
public class FinancialEventOutboxAdapter : IOutboxEventAdapter
{
    public const string FinancialEventPrefix = "financial.event.";
    public const string JournalEventPrefix = "fi.journal.";

    private readonly YuktiraDbContext _db;
    private readonly IFinancialEventStream _stream;

    public FinancialEventOutboxAdapter(YuktiraDbContext db, IFinancialEventStream stream)
    {
        _db = db;
        _stream = stream;
    }

    public bool CanHandle(string eventType) =>
        !string.IsNullOrWhiteSpace(eventType) &&
        (eventType.StartsWith(FinancialEventPrefix, StringComparison.OrdinalIgnoreCase) ||
         eventType.StartsWith(JournalEventPrefix, StringComparison.OrdinalIgnoreCase));

    public async Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default)
    {
        var correlationKey = message.MessageId.ToString("N");
        if (await _db.FinancialEvents.AnyAsync(e => e.CorrelationId == correlationKey, ct))
            return;

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(message.PayloadJson) ? "{}" : message.PayloadJson);
        var root = doc.RootElement;

        var streamId = root.TryGetProperty("streamId", out var sid) && Guid.TryParse(sid.GetString(), out var parsedSid)
            ? parsedSid
            : message.MessageId;
        var streamType = root.TryGetProperty("streamType", out var st) && !string.IsNullOrWhiteSpace(st.GetString())
            ? st.GetString()!
            : "UniversalJournal";
        var payload = root.TryGetProperty("payload", out var p) ? p.GetRawText() : message.PayloadJson;

        await _stream.EnqueueAsync(new FinancialEventInput
        {
            TenantId = message.TenantId ?? Guid.Empty,
            StreamId = streamId,
            StreamType = streamType,
            EventType = message.EventType,
            Payload = payload,
            CorrelationId = correlationKey
        }, ct);
    }
}
