using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Api.Middleware;
using YuktiraERP.Core.Exceptions;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Tests;

public class WriteInvariantsTests
{
    private sealed class ProdHostEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "YuktiraERP.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData(DomainErrorKind.NotFound, 404)]
    [InlineData(DomainErrorKind.Conflict, 409)]
    [InlineData(DomainErrorKind.Validation, 400)]
    [InlineData(DomainErrorKind.Forbidden, 403)]
    [InlineData(DomainErrorKind.Transient, 503)]
    public async Task GlobalExceptionMiddleware_MapsTypedDomainErrorsToConsistentProblemDetails(DomainErrorKind kind, int expectedStatus)
    {
        var mw = new GlobalExceptionMiddleware(
            _ => throw new DomainErrorException(kind, $"error:{kind}"),
            NullLogger<GlobalExceptionMiddleware>.Instance,
            new ProdHostEnv());

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await mw.InvokeAsync(ctx);

        Assert.Equal(expectedStatus, ctx.Response.StatusCode);
        Assert.Equal("application/problem+json", ctx.Response.ContentType);

        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.Equal(expectedStatus, doc.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(kind.ToString().ToUpperInvariant(), doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task GlobalExceptionMiddleware_MapsKmsUnavailableTo503_NeverSuccess()
    {
        var mw = new GlobalExceptionMiddleware(
            _ => throw new KmsUnavailableException("Vault unreachable"),
            NullLogger<GlobalExceptionMiddleware>.Instance,
            new ProdHostEnv());

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        await mw.InvokeAsync(ctx);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task AggregateAndOutboxCommitAtomicallyInSingleSaveChangesUnitOfWork()
    {
        var tenantId = Guid.NewGuid();
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"outbox_uow_{Guid.NewGuid():N}")
            .Options;

        await using var db = new YuktiraDbContext(opts) { TenantId = tenantId };

        var order = new SalesOrderEntity
        {
            TenantId = tenantId,
            OrderNumber = "SO-UOW-001",
            Amount = 1250.50m,
            CreatedAt = DateTime.UtcNow
        };
        var outbox = new YuktiraERP.Core.Domain.Common.OutboxMessage
        {
            TenantId = tenantId,
            EventType = "SalesOrder.Created",
            AggregateId = order.Id.ToString(),
            PayloadJson = JsonSerializer.Serialize(new { order.Id, order.OrderNumber, order.Amount })
        };

        db.SalesOrders.Add(order);
        db.OutboxMessages.Add(outbox);
        await db.SaveChangesAsync();

        Assert.Equal(1, await db.SalesOrders.CountAsync(o => o.Id == order.Id));
        Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.AggregateId == order.Id.ToString()));
    }
}
