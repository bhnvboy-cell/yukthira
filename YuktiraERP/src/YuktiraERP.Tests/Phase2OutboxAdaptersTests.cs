using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Messaging.Adapters;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class Phase2OutboxAdaptersTests
{
    private sealed class CapturingFinancialStream(YuktiraDbContext db) : IFinancialEventStream
    {
        public List<FinancialEventInput> Enqueued { get; } = new();
        public int ChannelDepth => Enqueued.Count;

        public async Task<FinancialEventEnvelope> EnqueueAsync(FinancialEventInput input, CancellationToken ct = default)
        {
            Enqueued.Add(input);
            var id = Guid.NewGuid();
            db.FinancialEvents.Add(new FinancialEventEntity
            {
                Id = id,
                TenantId = input.TenantId,
                StreamId = input.StreamId,
                StreamType = input.StreamType,
                EventType = input.EventType,
                Payload = input.Payload,
                CorrelationId = input.CorrelationId,
                Status = "Pending"
            });
            await db.SaveChangesAsync(ct);
            return new FinancialEventEnvelope { EventId = id, TenantId = input.TenantId, StreamId = input.StreamId, EventType = input.EventType, CorrelationId = input.CorrelationId };
        }

        public Task<int> DrainPendingAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<FinancialEventDto>> GetStreamAsync(Guid streamId, Guid tenantId) => Task.FromResult<IReadOnlyList<FinancialEventDto>>(Array.Empty<FinancialEventDto>());
        public Task<StreamReplayResult> ReplayAsync(Guid streamId, Guid tenantId, CancellationToken ct = default) => Task.FromResult(new StreamReplayResult());
    }

    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task FinancialEventOutboxAdapter_EnqueuesOnce_AndIsReplaySafe()
    {
        using var db = CreateDb();
        var stream = new CapturingFinancialStream(db);
        var adapter = new FinancialEventOutboxAdapter(db, stream);
        var tenantId = Guid.NewGuid();
        var msgId = Guid.NewGuid();

        Assert.True(adapter.CanHandle("fi.journal.posted"));
        Assert.True(adapter.CanHandle("financial.event.accrual"));
        Assert.False(adapter.CanHandle("mes.erp.confirmation"));

        var ctx = new OutboxAdapterContext(msgId, "fi.journal.posted", tenantId, "{\"streamType\":\"UniversalJournal\",\"payload\":{\"amount\":500}}", msgId.ToString());
        await adapter.HandleAsync(ctx);
        await adapter.HandleAsync(ctx); // replay must be ignored

        Assert.Single(stream.Enqueued);
        Assert.Equal(msgId.ToString("N"), stream.Enqueued[0].CorrelationId);
    }

    [Fact]
    public async Task MesErpOutboxAdapter_PostsConfirmationAndConsumption_Idempotently()
    {
        using var db = CreateDb();
        var ledger = new StockLedgerService(db);
        var adapter = new MesErpOutboxAdapter(ledger);
        var tenantId = Guid.NewGuid();

        Assert.True(adapter.CanHandle(MesErpOutboxAdapter.ConfirmationEvent));
        Assert.True(adapter.CanHandle(MesErpOutboxAdapter.ConsumptionEvent));
        Assert.True(adapter.CanHandle(MesErpOutboxAdapter.ScrapEvent));
        Assert.False(adapter.CanHandle("fi.journal.posted"));

        var confirmMsg = new OutboxAdapterContext(
            Guid.NewGuid(), MesErpOutboxAdapter.ConfirmationEvent, tenantId,
            "{\"materialCode\":\"FG-100\",\"materialName\":\"Finished Widget\",\"quantity\":25,\"plant\":\"1000\",\"storageLocation\":\"0001\",\"productionOrderNumber\":\"PRD-1\"}",
            "PRD-1");

        await adapter.HandleAsync(confirmMsg);
        await adapter.HandleAsync(confirmMsg); // idempotent replay

        Assert.Equal(25m, await ledger.GetOnHandAsync(tenantId, "FG-100", "1000", "0001"));

        var consumeMsg = new OutboxAdapterContext(
            Guid.NewGuid(), MesErpOutboxAdapter.ConsumptionEvent, tenantId,
            "{\"materialCode\":\"FG-100\",\"quantity\":5,\"plant\":\"1000\",\"storageLocation\":\"0001\",\"productionOrderNumber\":\"PRD-2\"}",
            "PRD-2");

        await adapter.HandleAsync(consumeMsg);
        Assert.Equal(20m, await ledger.GetOnHandAsync(tenantId, "FG-100", "1000", "0001"));

        var reconciliation = await ledger.ReconcileAsync(tenantId);
        Assert.True(reconciliation.IsConsistent);
    }
}
