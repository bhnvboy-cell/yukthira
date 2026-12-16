namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Offline-safe entry (E14): queued entries carry an idempotency key, replay in
/// sequence order, and a Version mismatch opens a conflict instead of silently
/// overwriting server data.
/// </summary>
public interface IOfflineReplayService
{
    /// <summary>Idempotent enqueue on (tenant, idempotency key); returns the existing entry on replay.</summary>
    Task<OfflineQueueEntry> EnqueueAsync(Guid tenantId, string deviceId, string userId, string idempotencyKey,
        long sequenceNumber, string entityType, string operation, Guid recordId, int clientVersion,
        string payloadJson, CancellationToken ct = default);

    Task<List<OfflineQueueEntry>> GetPendingAsync(Guid tenantId, string deviceId, CancellationToken ct = default);

    /// <summary>
    /// Replays pending entries in sequence order. The executor applies one entry;
    /// a server version newer than the client version opens a conflict (no overwrite).
    /// Already replayed entries are skipped, so replay is safe to repeat.
    /// </summary>
    Task<OfflineReplayResult> ReplayAsync(Guid tenantId, string deviceId,
        Func<OfflineQueueEntry, CancellationToken, Task<OfflineReplayOutcome>> executor,
        CancellationToken ct = default);
}

public record OfflineQueueEntry(Guid Id, string IdempotencyKey, long SequenceNumber, string EntityType,
    string Operation, Guid RecordId, int ClientVersion, string PayloadJson, string Status, string ErrorMessage);

public record OfflineReplayOutcome(bool Success, int ServerVersion, string? ServerPayloadJson = null,
    string? Error = null);

public record OfflineReplayResult(int Replayed, int Conflicts, int Failed, int SkippedAlreadyReplayed);
