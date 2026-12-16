using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize]
public abstract class ModuleCrudControllerBase<TEntity> : ControllerBase
    where TEntity : EntityBase, new()
{
    private static readonly PropertyInfo? TenantIdProperty =
        typeof(TEntity).GetProperty("TenantId") is { PropertyType: var t } p && (t == typeof(Guid) || t == typeof(Guid?))
            ? p
            : null;

    protected readonly IRepository<TEntity, Guid> Repo;
    protected readonly ITenantContext Tenant;

    /// <summary>Optional module code (e.g. "MM", "SD", "MD") for position-based authority checks.</summary>
    protected virtual string? AuthorityModule => null;

    protected ModuleCrudControllerBase(IRepository<TEntity, Guid> repo, ITenantContext tenant)
    {
        Repo = repo;
        Tenant = tenant;
    }

    private async Task<IActionResult?> CheckAuthorityAsync(Authority activity)
    {
        if (string.IsNullOrEmpty(AuthorityModule)) return null;
        if (User?.IsInRole(SecurityRoleRank.SuperUser) == true || User?.IsInRole(SecurityRoleRank.Admin) == true) return null;
        var svc = HttpContext?.RequestServices?.GetService<IUserPositionService>();
        if (svc == null) return null;
        var name = User?.Identity?.Name ?? "";
        if (!await svc.HasAuthorityAsync(Tenant.TenantId, name, AuthorityModule, activity))
            return StatusCode(403, new { error = $"Your position does not grant {activity} in {AuthorityModule}." });
        return null;
    }

    [HttpGet]
    public virtual async Task<IActionResult> GetAll()
    {
        if (await CheckAuthorityAsync(Authority.Display) is { } denied) return denied;
        var items = TenantIdProperty != null
            ? await Repo.FindAsync(BuildTenantPredicate(Tenant.TenantId))
            : await Repo.GetAllAsync();
        return Ok(new { data = items, tenantId = Tenant.TenantId });
    }

    [HttpGet("{id:guid}")]
    public virtual async Task<IActionResult> GetById(Guid id)
    {
        if (await CheckAuthorityAsync(Authority.Display) is { } denied) return denied;
        var item = await Repo.GetByIdAsync(id);
        if (item == null || !BelongsToCurrentTenant(item))
            return NotFound();
        return Ok(new { data = item, tenantId = Tenant.TenantId });
    }

    [HttpPost]
    [Authorize(Policy = "PowerUserOrAbove")]
    public virtual async Task<IActionResult> Create([FromBody] TEntity model)
    {
        if (await CheckAuthorityAsync(Authority.Create) is { } denied) return denied;
        model.Id = Guid.NewGuid();
        SetCurrentTenant(model);
        await Repo.AddAsync(model);
        return Ok(new { success = true, id = model.Id, tenantId = Tenant.TenantId });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public virtual async Task<IActionResult> Update(Guid id, [FromBody] TEntity model)
    {
        if (await CheckAuthorityAsync(Authority.Change) is { } denied) return denied;
        var existing = (await Repo.FindAsync(e => e.Id == id)).FirstOrDefault();
        if (existing == null || !BelongsToCurrentTenant(existing))
            return NotFound();

        model.Id = id;
        SetCurrentTenant(model);
        await Repo.UpdateAsync(model);
        return Ok(new { success = true, tenantId = Tenant.TenantId });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public virtual async Task<IActionResult> Delete(Guid id)
    {
        if (await CheckAuthorityAsync(Authority.Delete) is { } denied) return denied;
        var existing = (await Repo.FindAsync(e => e.Id == id)).FirstOrDefault();
        if (existing == null || !BelongsToCurrentTenant(existing))
            return NotFound();

        await Repo.DeleteAsync(id);
        return Ok(new { success = true, tenantId = Tenant.TenantId });
    }

    private bool BelongsToCurrentTenant(TEntity entity)
    {
        if (TenantIdProperty == null)
            return true;

        var value = TenantIdProperty.GetValue(entity);
        return value is Guid tid && tid == Tenant.TenantId;
    }

    private void SetCurrentTenant(TEntity entity)
    {
        if (TenantIdProperty != null && TenantIdProperty.CanWrite)
            TenantIdProperty.SetValue(entity, Tenant.TenantId);
    }

    private static Expression<Func<TEntity, bool>> BuildTenantPredicate(Guid tenantId)
    {
        var param = Expression.Parameter(typeof(TEntity), "e");
        var prop = Expression.Property(param, TenantIdProperty!);
        Expression target = TenantIdProperty!.PropertyType == typeof(Guid?)
            ? Expression.Constant((Guid?)tenantId, typeof(Guid?))
            : Expression.Constant(tenantId, typeof(Guid));
        var body = Expression.Equal(prop, target);
        return Expression.Lambda<Func<TEntity, bool>>(body, param);
    }
}
