using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Route("api/admin/tenants")]
[Authorize(Policy = "AdminOrAbove")]
public class AdminTenantController : ControllerBase
{
    private readonly IRepository<TenantEntity, Guid> _tenants;
    private readonly YuktiraDbContext _db;

    public AdminTenantController(IRepository<TenantEntity, Guid> tenants, YuktiraDbContext db)
    {
        _tenants = tenants;
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(new { data = await _tenants.GetAllAsync() });

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var item = await _tenants.GetByIdAsync(id);
        return item == null ? NotFound() : Ok(new { data = item });
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] TenantEntity model)
    {
        model.Id = Guid.NewGuid();
        await _tenants.AddAsync(model);
        return Ok(new { success = true, id = model.Id });
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] TenantEntity model)
    {
        model.Id = id;
        await _tenants.UpdateAsync(model);
        return Ok(new { success = true });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await _tenants.DeleteAsync(id);
        return Ok(new { success = true });
    }

    [HttpPost("{id:guid}/clone")]
    public async Task<IActionResult> CloneToSandbox(Guid id, [FromBody] TenantCloneRequest request)
    {
        var source = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (source == null) return NotFound();

        var clone = new TenantEntity
        {
            Id = Guid.NewGuid(),
            Code = request.NewCode.Trim(),
            Name = string.IsNullOrWhiteSpace(request.NewName) ? $"{source.Name} (Sandbox)" : request.NewName.Trim(),
            Status = "ACTIVE",
            MaxUsers = source.MaxUsers,
            MaxStorageMb = source.MaxStorageMb,
            MaxApiRequestsPerMinute = source.MaxApiRequestsPerMinute
        };
        _db.Tenants.Add(clone);

        var rules = await _db.AccountDeterminationRules.AsNoTracking().Where(r => r.TenantId == id).ToListAsync();
        foreach (var r in rules)
        {
            _db.AccountDeterminationRules.Add(new AccountDeterminationRuleEntity
            {
                TenantId = clone.Id,
                TransactionKey = r.TransactionKey,
                ValuationClass = r.ValuationClass,
                AccountCode = r.AccountCode,
                Description = r.Description,
                IsActive = r.IsActive
            });
        }

        await _db.SaveChangesAsync();
        return Ok(new { success = true, sourceTenantId = id, clonedTenant = clone, clonedAccountRules = rules.Count });
    }

    [HttpGet("{id:guid}/export")]
    public async Task<IActionResult> ExportTenant(Guid id)
    {
        var tenant = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();

        var orgs = await _db.OrgStructures.AsNoTracking().Where(o => o.TenantId == id).ToListAsync();
        var rules = await _db.AccountDeterminationRules.AsNoTracking().Where(r => r.TenantId == id).ToListAsync();
        return Ok(new { tenant, orgStructures = orgs, accountDeterminationRules = rules, exportedAt = DateTime.UtcNow });
    }

    [HttpPost("{id:guid}/suspend")]
    public async Task<IActionResult> Suspend(Guid id)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();
        tenant.Status = "SUSPENDED";
        tenant.SuspendedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, tenant.Id, tenant.Status, tenant.SuspendedAt });
    }

    [HttpPost("{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();
        tenant.Status = "ARCHIVED";
        tenant.ArchivedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, tenant.Id, tenant.Status, tenant.ArchivedAt });
    }

    [HttpPut("{id:guid}/quotas")]
    public async Task<IActionResult> UpdateQuotas(Guid id, [FromBody] TenantQuotaRequest request)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();
        tenant.MaxUsers = Math.Max(1, request.MaxUsers);
        tenant.MaxStorageMb = Math.Max(100, request.MaxStorageMb);
        tenant.MaxApiRequestsPerMinute = Math.Max(10, request.MaxApiRequestsPerMinute);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, data = tenant });
    }
}

public class TenantCloneRequest
{
    public string NewCode { get; set; } = string.Empty;
    public string? NewName { get; set; }
}

public class TenantQuotaRequest
{
    public int MaxUsers { get; set; } = 100;
    public int MaxStorageMb { get; set; } = 10240;
    public int MaxApiRequestsPerMinute { get; set; } = 1000;
}
