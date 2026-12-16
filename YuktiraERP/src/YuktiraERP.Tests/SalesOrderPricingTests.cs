using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using YuktiraERP.Api.Controllers.Modules;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class SalesOrderPricingTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"so_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static SOController CreateController(YuktiraDbContext db, Guid tenantId)
    {
        var tenant = new Mock<ITenantContext>();
        tenant.SetupGet(t => t.TenantId).Returns(tenantId);

        var bus = new Mock<IMessageBus>();
        bus.Setup(b => b.PublishAsync(It.IsAny<MessageEnvelope<object>>())).Returns(Task.CompletedTask);

        var inventory = new Mock<IInventoryService>();

        return new SOController(db, tenant.Object, inventory.Object, bus.Object, new ConditionPricingService(db));
    }

    private static async Task SeedConditionsAsync(YuktiraDbContext db, Guid tenantId, bool includeTax)
    {
        var now = DateTime.UtcNow;
        db.ConditionTypes.AddRange(
            new ConditionTypeEntity { TenantId = tenantId, Code = "PR00", CalculationType = "AMOUNT", Polarity = "ADDITIVE" },
            new ConditionTypeEntity
            {
                TenantId = tenantId, Code = "MWST", CalculationType = "PERCENT",
                Polarity = "ADDITIVE", AccountKey = "MWS"
            });

        var seq = new AccessSequenceEntity { TenantId = tenantId, Code = "Z001", Priority = 10, Active = true };
        db.AccessSequences.Add(seq);
        db.AccessSteps.Add(new AccessStepEntity
        {
            TenantId = tenantId, SequenceId = seq.Id, StepNo = 10, ConditionTypeCode = "PR00"
        });
        if (includeTax)
        {
            db.AccessSteps.Add(new AccessStepEntity
            {
                TenantId = tenantId, SequenceId = seq.Id, StepNo = 40, ConditionTypeCode = "MWST"
            });
        }

        db.ConditionRecords.Add(new ConditionRecordEntity
        {
            TenantId = tenantId, ConditionTypeCode = "PR00", SequenceCode = "Z001",
            ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), Amount = 50m, Currency = "USD", Uom = "EA"
        });
        if (includeTax)
        {
            db.ConditionRecords.Add(new ConditionRecordEntity
            {
                TenantId = tenantId, ConditionTypeCode = "MWST", SequenceCode = "Z001",
                ValidFrom = now.AddDays(-1), ValidTo = now.AddDays(1), PercentageValue = 15m, Currency = "USD", Uom = "EA"
            });
        }

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Create_UsesConditionEnginePrice_AndPersistsTax()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        await SeedConditionsAsync(db, tenantId, includeTax: true);
        var controller = CreateController(db, tenantId);

        var result = await controller.Create(new CreateSalesOrderRequest
        {
            CustomerName = "Acme",
            Currency = "USD",
            Lines = new List<SalesOrderLineRequest>
            {
                new() { MaterialName = "MAT01", Quantity = 10m, UOM = "EA", UnitPrice = 1m }
            }
        });

        Assert.IsType<OkObjectResult>(result);

        var order = await db.SalesOrders.SingleAsync();
        var line = await db.SalesOrderLines.SingleAsync();
        Assert.Equal(500m, order.Amount);
        Assert.Equal(75m, order.TaxAmount);
        Assert.Equal(575m, order.GrossAmount);

        Assert.Equal(50m, line.UnitPrice);
        Assert.Equal(500m, line.TotalPrice);
        Assert.Equal(75m, line.TaxAmount);
        Assert.Equal(575m, line.GrossAmount);
    }

    [Fact]
    public async Task Create_FallsBackToCallerPrice_WhenNoConditionsExist()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var controller = CreateController(db, tenantId);

        var result = await controller.Create(new CreateSalesOrderRequest
        {
            CustomerName = "Acme",
            Currency = "USD",
            Lines = new List<SalesOrderLineRequest>
            {
                new() { MaterialName = "MAT01", Quantity = 2m, UOM = "EA", UnitPrice = 30m }
            }
        });

        Assert.IsType<OkObjectResult>(result);

        var order = await db.SalesOrders.SingleAsync();
        var line = await db.SalesOrderLines.SingleAsync();
        Assert.Equal(60m, order.Amount);
        Assert.Equal(0m, order.TaxAmount);
        Assert.Equal(60m, order.GrossAmount);
        Assert.Equal(30m, line.UnitPrice);
        Assert.Equal(60m, line.TotalPrice);
    }
}
