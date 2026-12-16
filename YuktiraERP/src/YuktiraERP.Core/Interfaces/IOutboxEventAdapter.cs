namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Adapter that turns the canonical transactional outbox into a subscriber
/// (D-004/rule 2). Secondary mechanisms (integration queue, financial event
/// stream, MES outbox, webhooks, SignalR) are fed from outbox messages instead
/// of being written to directly. Adapters MUST be idempotent: a failed message
/// is retried and the adapter runs again.
/// </summary>
public interface IOutboxEventAdapter
{
    bool CanHandle(string eventType);
    Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default);
}

public record OutboxAdapterContext(Guid MessageId, string EventType, Guid? TenantId,
    string PayloadJson, string AggregateId);
