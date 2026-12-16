using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Messaging.Adapters;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class OutboxUnificationTests
{
    private sealed class RecordingAdapter : IOutboxEventAdapter
    {
        public List<OutboxAdapterContext> Handled { get; } = new();
        public bool ShouldThrow { get; set; }

        public bool CanHandle(string eventType) => eventType == IntegrationQueueOutboxAdapter.EventTypeName;

        public Task HandleAsync(OutboxAdapterContext message, CancellationToken ct = default)
        {
            if (ShouldThrow) throw new InvalidOperationException("adapter exploded");
            Handled.Add(message);
            return Task.CompletedTask;
        }
    }

    private static (ServiceProvider Provider, RecordingAdapter Adapter, string DbName) BuildProcessorHost()
    {
        var dbName = Guid.NewGuid().ToString();
        var adapter = new RecordingAdapter();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<YuktiraDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddScoped<IOutboxEventAdapter>(_ => adapter);
        var provider = services.BuildServiceProvider();
        return (provider, adapter, dbName);
    }

    private static async Task<Guid> SeedOutboxMessageAsync(ServiceProvider provider, string eventType, string payload = "{}")
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YuktiraDbContext>();
        var message = new OutboxMessage
        {
            TenantId = Guid.NewGuid(),
            EventType = eventType,
            AggregateId = "AGG-1",
            PayloadJson = payload
        };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();
        return message.Id;
    }

    [Fact]
    public async Task Processor_RunsMatchingAdapter_AndMarksPublished()
    {
        var (provider, adapter, _) = BuildProcessorHost();
        await using var _p = provider;
        var messageId = await SeedOutboxMessageAsync(provider, IntegrationQueueOutboxAdapter.EventTypeName,
            "{\"messageType\":\"order.sync\"}");

        var processor = new OutboxBackgroundProcessor(provider, NullLogger<OutboxBackgroundProcessor>.Instance);
        var processed = await processor.ProcessBatchAsync();

        Assert.Equal(1, processed);
        Assert.Single(adapter.Handled);
        Assert.Equal(messageId, adapter.Handled[0].MessageId);

        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YuktiraDbContext>();
        Assert.True((await db.OutboxMessages.SingleAsync()).IsPublished);
    }

    [Fact]
    public async Task Processor_AdapterFailure_MarksMessageFailed_NotPublished()
    {
        var (provider, adapter, _) = BuildProcessorHost();
        await using var _p = provider;
        adapter.ShouldThrow = true;
        await SeedOutboxMessageAsync(provider, IntegrationQueueOutboxAdapter.EventTypeName);

        var processor = new OutboxBackgroundProcessor(provider, NullLogger<OutboxBackgroundProcessor>.Instance);
        var processed = await processor.ProcessBatchAsync();

        Assert.Equal(0, processed);
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YuktiraDbContext>();
        var message = await db.OutboxMessages.SingleAsync();
        Assert.False(message.IsPublished);
        Assert.Equal(1, message.RetryCount);
        Assert.Contains("adapter exploded", message.LastError);
    }

    [Fact]
    public async Task Processor_DoesNotInvoke_NonMatchingAdapter()
    {
        var (provider, adapter, _) = BuildProcessorHost();
        await using var _p = provider;
        await SeedOutboxMessageAsync(provider, "some.other.event");

        var processor = new OutboxBackgroundProcessor(provider, NullLogger<OutboxBackgroundProcessor>.Instance);
        await processor.ProcessBatchAsync();

        Assert.Empty(adapter.Handled);
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YuktiraDbContext>();
        Assert.True((await db.OutboxMessages.SingleAsync()).IsPublished);
    }

    [Fact]
    public async Task IntegrationQueueAdapter_EnqueuesOnce_OnReplay()
    {
        await using var db = new YuktiraDbContext(
            new DbContextOptionsBuilder<YuktiraDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        var adapter = new IntegrationQueueOutboxAdapter(db);
        var tenantId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var context = new OutboxAdapterContext(messageId, IntegrationQueueOutboxAdapter.EventTypeName, tenantId,
            "{\"messageType\":\"order.sync\",\"payload\":{\"orderId\":\"SO-1\"},\"targetSystem\":\"EXT\"}", "SO-1");

        await adapter.HandleAsync(context);
        await adapter.HandleAsync(context); // replay

        var row = await db.IntegrationQueues.SingleAsync();
        Assert.Equal("order.sync", row.MessageType);
        Assert.Equal("EXT", row.TargetSystem);
        Assert.Equal(messageId, row.SourceOutboxMessageId);
        Assert.Contains("SO-1", row.Payload);
        Assert.Equal(tenantId, row.TenantId);
    }

    [Fact]
    public async Task IntegrationQueueAdapter_IgnoresOtherEventTypes()
    {
        await using var db = new YuktiraDbContext(
            new DbContextOptionsBuilder<YuktiraDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
        var adapter = new IntegrationQueueOutboxAdapter(db);

        Assert.False(adapter.CanHandle("journal.posted"));
        Assert.True(adapter.CanHandle(IntegrationQueueOutboxAdapter.EventTypeName));
        Assert.Empty(await db.IntegrationQueues.ToListAsync());
    }
}
