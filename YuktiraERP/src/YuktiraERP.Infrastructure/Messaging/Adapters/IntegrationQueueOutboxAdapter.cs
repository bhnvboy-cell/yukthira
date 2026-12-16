using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Messaging.Adapters;

/// <summary>
/// Feeds the integration queue from the canonical outbox (D-004). Event type:
/// <c>integration.queue.enqueue</c> with payload
/// <c>{ "messageType": "...", "payload": {...}, "targetSystem": "..." }</c>.
/// Replay-safe via SourceOutboxMessageId.
/// </summary>
public class IntegrationQueueOutboxAdapter : IOutboxEventAdapter
{
    public const string EventTypeName = "integration.queue.enqueue";
    private readonly YuktiraDbContext _db;

    public IntegrationQueueOutboxAdapter(YuktiraDbContext db) => _db = db;

    public bool CanHandle(string eventType) =>
        string.Equals(eventType, EventTypeName, StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default)
    {
        // Idempotent replay: the same outbox message must enqueue at most once.
        if (await _db.IntegrationQueues.AnyAsync(q => q.SourceOutboxMessageId == message.MessageId, ct))
            return;

        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(message.PayloadJson) ? "{}" : message.PayloadJson);
        var root = doc.RootElement;

        var entity = new IntegrationQueueEntity
        {
            TenantId = message.TenantId ?? Guid.Empty,
            MessageType = root.TryGetProperty("messageType", out var mt) ? mt.GetString() ?? "" : "",
            Payload = root.TryGetProperty("payload", out var p) ? p.GetRawText() : message.PayloadJson,
            TargetSystem = root.TryGetProperty("targetSystem", out var ts) ? ts.GetString() ?? "" : "",
            SourceOutboxMessageId = message.MessageId
        };
        _db.IntegrationQueues.Add(entity);
        await _db.SaveChangesAsync(ct);
    }
}
