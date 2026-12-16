using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class OfflineReplayServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Task<OfflineQueueEntry> Enqueue(YuktiraDbContext db, Guid tenantId, string key, long seq,
        int clientVersion = 1) =>
        new OfflineReplayService(db).EnqueueAsync(tenantId, "DEV-1", "alice", key, seq, "PurchaseOrder", "Update",
            Guid.NewGuid(), clientVersion, "{\"qty\":5}");

    [Fact]
    public async Task Enqueue_IsIdempotent_OnKey()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var first = await Enqueue(db, tenantId, "KEY-1", 1);
        var replay = await Enqueue(db, tenantId, "KEY-1", 1);

        Assert.Equal(first.Id, replay.Id);
        Assert.Single(await db.OfflineQueueEntries.ToListAsync());
    }

    [Fact]
    public async Task Replay_ProcessesInSequenceOrder()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        await Enqueue(db, tenantId, "K2", 2);
        await Enqueue(db, tenantId, "K1", 1);
        await Enqueue(db, tenantId, "K3", 3);

        var order = new List<long>();
        var result = await new OfflineReplayService(db).ReplayAsync(tenantId, "DEV-1", (entry, ct) =>
        {
            order.Add(entry.SequenceNumber);
            return Task.FromResult(new OfflineReplayOutcome(true, entry.ClientVersion));
        });

        Assert.Equal(new long[] { 1, 2, 3 }, order);
        Assert.Equal(3, result.Replayed);
    }

    [Fact]
    public async Task Replay_IsRepeatable_SecondRunSkips()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        await Enqueue(db, tenantId, "K1", 1);
        var svc = new OfflineReplayService(db);

        var calls = 0;
        await svc.ReplayAsync(tenantId, "DEV-1", (e, ct) => { calls++; return Task.FromResult(new OfflineReplayOutcome(true, 1)); });
        var second = await svc.ReplayAsync(tenantId, "DEV-1", (e, ct) => { calls++; return Task.FromResult(new OfflineReplayOutcome(true, 1)); });

        Assert.Equal(1, calls);
        Assert.Equal(1, second.SkippedAlreadyReplayed);
        Assert.Equal(0, second.Replayed);
    }

    [Fact]
    public async Task VersionMismatch_OpensConflict_AndDoesNotOverwrite()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        await Enqueue(db, tenantId, "K1", 1, clientVersion: 1);

        var result = await new OfflineReplayService(db).ReplayAsync(tenantId, "DEV-1", (entry, ct) =>
            Task.FromResult(new OfflineReplayOutcome(false, ServerVersion: 7,
                ServerPayloadJson: "{\"qty\":99}", Error: "Version mismatch")));

        Assert.Equal(1, result.Conflicts);
        var entry = await db.OfflineQueueEntries.SingleAsync();
        Assert.Equal("Conflict", entry.Status);
        var conflict = await db.OfflineSyncConflicts.SingleAsync();
        Assert.Equal("Open", conflict.Status);
        Assert.Equal(1, conflict.ClientVersion);
        Assert.Equal(7, conflict.ServerVersion);
        Assert.Contains("99", conflict.ServerPayloadJson);
    }

    [Fact]
    public async Task ExecutorError_MarksFailed_AndCanRetry()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        await Enqueue(db, tenantId, "K1", 1);
        var svc = new OfflineReplayService(db);

        var first = await svc.ReplayAsync(tenantId, "DEV-1", (e, ct) =>
            Task.FromResult(new OfflineReplayOutcome(false, 0, Error: "network down")));
        Assert.Equal(1, first.Failed);

        var second = await svc.ReplayAsync(tenantId, "DEV-1", (e, ct) =>
            Task.FromResult(new OfflineReplayOutcome(true, 1)));
        Assert.Equal(1, second.Replayed);
        Assert.Equal("Replayed", (await db.OfflineQueueEntries.SingleAsync()).Status);
    }

    [Fact]
    public async Task Queue_IsTenantIsolated()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        await Enqueue(db, tenantA, "K1", 1);

        Assert.Single(await new OfflineReplayService(db).GetPendingAsync(tenantA, "DEV-1"));
        Assert.Empty(await new OfflineReplayService(db).GetPendingAsync(Guid.NewGuid(), "DEV-1"));
    }

    [Fact]
    public async Task EmptyKey_IsRejected()
    {
        using var db = CreateDb();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new OfflineReplayService(db).EnqueueAsync(Guid.NewGuid(), "D", "alice", " ", 1, "PO", "U", Guid.NewGuid(), 0, "{}"));
    }
}
