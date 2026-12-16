using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Api.Filters;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Route("api/sd/[controller]")]
[Authorize]
[RequireAuthority("SD", Authority.Display)]
public class SOController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IInventoryService _inventoryService;
    private readonly IMessageBus _messageBus;
    private readonly IConditionPricingService _conditionPricing;

    public SOController(
        YuktiraDbContext db,
        ITenantContext tenant,
        IInventoryService inventoryService,
        IMessageBus messageBus,
        IConditionPricingService conditionPricing)
    {
        _db = db;
        _tenant = tenant;
        _inventoryService = inventoryService;
        _messageBus = messageBus;
        _conditionPricing = conditionPricing;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.SalesOrders
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();
        return Ok(new { data = items, tenantId = _tenant.TenantId });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var order = await _db.SalesOrders.FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) return NotFound();
        var lines = await _db.SalesOrderLines.Where(l => l.SalesOrderId == id).ToListAsync();
        return Ok(new { data = order, lines, tenantId = _tenant.TenantId });
    }

    [HttpPost]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("SD", Authority.Create)]
    public async Task<IActionResult> Create([FromBody] CreateSalesOrderRequest request)
    {
        var orderDate = request.OrderDate == default
            ? DateTime.UtcNow
            : DateTime.SpecifyKind(request.OrderDate, DateTimeKind.Utc);

        var order = new SalesOrderEntity
        {
            OrderNumber = request.OrderNumber ?? $"SO-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid():N}"[..18],
            CustomerName = request.CustomerName ?? "",
            OrderDate = orderDate,
            Status = "Pending"
        };
        _db.SalesOrders.Add(order);

        var customer = string.IsNullOrWhiteSpace(request.CustomerName)
            ? null
            : await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Name == request.CustomerName);
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "USD" : request.Currency!;

        decimal orderNet = 0m;
        decimal orderTax = 0m;
        int lineCount = 0;

        foreach (var line in request.Lines ?? new())
        {
            lineCount++;
            var unitPrice = line.UnitPrice;
            var netAmount = Math.Round(line.Quantity * line.UnitPrice, 2);
            var lineTax = 0m;

            // Drive the sales-order price from the condition engine when conditions are configured.
            // The engine's PR00 base-price condition defines the price; caller-provided UnitPrice is
            // only the fallback when no applicable condition exists.
            var pricing = await _conditionPricing.SimulateAsync(
                _tenant.TenantId,
                new PriceContext(
                    MaterialCode: line.MaterialName,
                    MaterialGroup: "",
                    CustomerCode: customer?.Code ?? "",
                    CustomerGroup: "",
                    SalesOrg: request.SalesOrg ?? "",
                    DistributionChannel: request.DistributionChannel ?? "",
                    Plant: request.Plant ?? "",
                    Quantity: line.Quantity,
                    Uom: line.UOM,
                    Currency: currency,
                    BaseUnitPrice: null),
                orderDate);

            if (pricing.Success && pricing.NetAmount > 0)
            {
                netAmount = pricing.NetAmount;
                lineTax = pricing.TaxAmount;
                unitPrice = line.Quantity == 0
                    ? 0m
                    : Math.Round(pricing.NetAmount / line.Quantity, 4);
            }

            orderNet += netAmount;
            orderTax += lineTax;

            _db.SalesOrderLines.Add(new SalesOrderLineEntity
            {
                SalesOrderId = order.Id,
                MaterialName = line.MaterialName,
                Quantity = line.Quantity,
                UOM = line.UOM,
                UnitPrice = unitPrice,
                TotalPrice = netAmount,
                TaxAmount = lineTax,
                GrossAmount = netAmount + lineTax
            });
        }

        order.ItemCount = lineCount;
        order.Amount = Math.Round(orderNet, 2);
        order.TaxAmount = Math.Round(orderTax, 2);
        order.GrossAmount = Math.Round(order.Amount + order.TaxAmount, 2);

        await _db.SaveChangesAsync();

        var envelope = new MessageEnvelope<object>
        {
            TenantId = _tenant.TenantId,
            CorrelationId = order.Id.ToString(),
            Payload = new { eventType = "order.created", orderId = order.Id, orderNumber = order.OrderNumber }
        };
        await _messageBus.PublishAsync(envelope);

        return Ok(new
        {
            success = true,
            id = order.Id,
            orderNumber = order.OrderNumber,
            amount = order.Amount,
            taxAmount = order.TaxAmount,
            grossAmount = order.GrossAmount,
            tenantId = _tenant.TenantId
        });
    }

    [HttpPost("{id:guid}/confirm")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("SD", Authority.Approve)]
    public async Task<IActionResult> Confirm(Guid id)
    {
        var order = await _db.SalesOrders.FindAsync(id);
        if (order == null) return NotFound();

        var lines = await _db.SalesOrderLines.Where(l => l.SalesOrderId == id).ToListAsync();
        foreach (var line in lines)
        {
            var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == line.MaterialName || m.Code == line.MaterialName);
            if (material != null)
            {
                var atp = await _inventoryService.CheckAvailabilityAsync(material.Id, line.Quantity, DateTime.UtcNow.AddDays(7));
                if (!atp.IsAvailable)
                {
                    return BadRequest(new { error = $"Insufficient stock for {line.MaterialName}. Available: {atp.AvailableQuantity}, Required: {line.Quantity}" });
                }
            }
        }

        order.Status = "Confirmed";
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var envelope = new MessageEnvelope<object>
        {
            TenantId = _tenant.TenantId,
            CorrelationId = order.Id.ToString(),
            Payload = new { eventType = "order.confirmed", orderId = order.Id, orderNumber = order.OrderNumber }
        };
        await _messageBus.PublishAsync(envelope);

        return Ok(new { success = true, tenantId = _tenant.TenantId });
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("SD", Authority.Change)]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var order = await _db.SalesOrders.FindAsync(id);
        if (order == null) return NotFound();
        order.Status = "Cancelled";
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, tenantId = _tenant.TenantId });
    }

    [HttpPost("{id:guid}/deliver")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("SD", Authority.Post)]
    public async Task<IActionResult> Deliver(Guid id)
    {
        var order = await _db.SalesOrders.FindAsync(id);
        if (order == null) return NotFound();
        if (order.Status != "Confirmed")
            return BadRequest(new { error = "Only confirmed orders can be delivered" });

        var lines = await _db.SalesOrderLines.Where(l => l.SalesOrderId == id).ToListAsync();
        if (lines.Count > 0)
        {
            foreach (var line in lines)
            {
                var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == line.MaterialName || m.Code == line.MaterialName);
                if (material == null)
                    return BadRequest(new { error = $"Material not found for line: {line.MaterialName}" });
                if (material.Stock < line.Quantity)
                    return BadRequest(new { error = $"Insufficient stock for {line.MaterialName}: available {material.Stock}, required {line.Quantity}" });
            }

            foreach (var line in lines)
            {
                var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == line.MaterialName || m.Code == line.MaterialName);
                material!.Stock -= line.Quantity;
                material.UpdatedAt = DateTime.UtcNow;
            }
        }

        order.Status = "Delivered";
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var envelope = new MessageEnvelope<object>
        {
            TenantId = _tenant.TenantId,
            CorrelationId = order.Id.ToString(),
            Payload = new { eventType = "order.shipped", orderId = order.Id, orderNumber = order.OrderNumber }
        };
        await _messageBus.PublishAsync(envelope);

        return Ok(new { success = true, orderId = order.Id, status = order.Status, tenantId = _tenant.TenantId });
    }
}

public class CreateSalesOrderRequest
{
    public string? OrderNumber { get; set; }
    public string? CustomerName { get; set; }
    public DateTime OrderDate { get; set; }
    public string? Currency { get; set; }
    public string? SalesOrg { get; set; }
    public string? DistributionChannel { get; set; }
    public string? Plant { get; set; }
    public List<SalesOrderLineRequest> Lines { get; set; } = new();
}

public class SalesOrderLineRequest
{
    public string MaterialName { get; set; } = "";
    public decimal Quantity { get; set; }
    public string UOM { get; set; } = "EA";
    public decimal UnitPrice { get; set; }
}
