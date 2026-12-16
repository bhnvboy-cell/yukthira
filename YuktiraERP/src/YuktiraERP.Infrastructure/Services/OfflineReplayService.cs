using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class OfflineReplayService : IOfflineReplayService
{
    private readonly YuktiraDbContext _db;

    public OfflineReplayService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<OfflineQueueEntry> EnqueueAsync(Guid tenantId, string deviceId, string userId,
        string idempotencyKey, long sequenceNumber, string entityType, string operation, Guid recordId,
        int clientVersion, string payloadJson, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));

        var existing = await _db.OfflineQueueEntries.FirstOrDefaultAsync(e =>
            e.TenantId == tenantId && e.IdempotencyKey == idempotencyKey, ct);
        if (existing != null) return ToEntry(existing);

        var entry = new OfflineQueueEntryEntity
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            UserId = userId,
            IdempotencyKey = idempotencyKey,
            SequenceNumber = sequenceNumber,
            EntityType = entityType,
            Operation = operation,
            RecordId = recordId,
            ClientVersion = clientVersion,
            PayloadJson = string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson,
            Status = "Queued"
        };
        _db.OfflineQueueEntries.Add(entry);
        await _db.SaveChangesAsync(ct);
        return ToEntry(entry);
    }

    public async Task<List<OfflineQueueEntry>> GetPendingAsync(Guid tenantId, string deviceId,
        CancellationToken ct = default)
    {
        return await _db.OfflineQueueEntries.AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.DeviceId == deviceId && e.Status == "Queued")
            .OrderBy(e => e.SequenceNumber)
            .Select(e => new OfflineQueueEntry(e.Id, e.IdempotencyKey, e.SequenceNumber, e.EntityType,
                e.Operation, e.RecordId, e.ClientVersion, e.PayloadJson, e.Status, e.ErrorMessage))
            .ToListAsync(ct);
    }

    public async Task<OfflineReplayResult> ReplayAsync(Guid tenantId, string deviceId,
        Func<OfflineQueueEntry, CancellationToken, Task<OfflineReplayOutcome>> executor,
        CancellationToken ct = default)
    {
        var entries = await _db.OfflineQueueEntries
            .Where(e => e.TenantId == tenantId && e.DeviceId == deviceId)
            .OrderBy(e => e.SequenceNumber)
            .ToListAsync(ct);

        int replayed = 0, conflicts = 0, failed = 0, skipped = 0;

        foreach (var entry in entries)
        {
            if (entry.Status == "Replayed")
            {
                skipped++;
                continue;
            }
            if (entry.Status != "Queued" && entry.Status != "Failed")
                continue; // Conflict entries need a manual resolution first.

            var outcome = await executor(ToEntry(entry), ct);

            if (outcome.Success && outcome.ServerVersion <= entry.ClientVersion)
            {
                entry.Status = "Replayed";
                entry.ReplayedAtUtc = DateTime.UtcNow;
                entry.ErrorMessage = "";
                replayed++;
            }
            else if (!outcome.Success && outcome.ServerVersion > entry.ClientVersion)
            {
                // Version mismatch: never overwrite silently; open a conflict.
                entry.Status = "Conflict";
                entry.ErrorMessage = outcome.Error ?? "Version conflict";
                _db.OfflineSyncConflicts.Add(new OfflineSyncConflictEntity
                {
                    TenantId = tenantId,
                    DeviceId = deviceId,
                    EntityType = entry.EntityType,
                    RecordId = entry.RecordId,
                    ClientVersion = entry.ClientVersion,
                    ServerVersion = outcome.ServerVersion,
                    ClientPayloadJson = entry.PayloadJson,
                    ServerPayloadJson = outcome.ServerPayloadJson ?? "{}",
                    Status = "Open",
                    ResolutionStrategy = "ServerWins"
                });
                conflicts++;
            }
            else
            {
                entry.Status = "Failed";
                entry.ErrorMessage = outcome.Error ?? "Replay failed";
                failed++;
            }

            await _db.SaveChangesAsync(ct);
        }

        return new OfflineReplayResult(replayed, conflicts, failed, skipped);
    }

    private static OfflineQueueEntry ToEntry(OfflineQueueEntryEntity e) => new(e.Id, e.IdempotencyKey,
        e.SequenceNumber, e.EntityType, e.Operation, e.RecordId, e.ClientVersion, e.PayloadJson, e.Status,
        e.ErrorMessage);
}
