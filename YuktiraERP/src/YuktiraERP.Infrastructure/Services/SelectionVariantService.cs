using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class SelectionVariantService : ISelectionVariantService
{
    private readonly YuktiraDbContext _db;

    public SelectionVariantService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<Guid> SaveAsync(Guid tenantId, string userId, string? role, string tCode, string name,
        string filterJson, bool shared = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("User and variant name are required.");

        var entity = await _db.SelectionVariants.FirstOrDefaultAsync(v =>
            v.TenantId == tenantId && v.UserId == userId && v.TCode == tCode && v.Name == name, ct);

        if (entity == null)
        {
            entity = new SelectionVariantEntity
            {
                TenantId = tenantId,
                UserId = userId,
                Role = role ?? "",
                TCode = tCode,
                Name = name,
                FilterJson = filterJson,
                IsShared = shared
            };
            _db.SelectionVariants.Add(entity);
        }
        else
        {
            entity.FilterJson = filterJson;
            entity.IsShared = shared;
            if (!string.IsNullOrWhiteSpace(role)) entity.Role = role;
        }

        await _db.SaveChangesAsync(ct);
        return entity.Id;
    }

    public async Task<SelectionVariantInfo?> GetAsync(Guid tenantId, string userId, string? role, string tCode,
        string name, CancellationToken ct = default)
    {
        var own = await _db.SelectionVariants.AsNoTracking().FirstOrDefaultAsync(v =>
            v.TenantId == tenantId && v.UserId == userId && v.TCode == tCode && v.Name == name, ct);
        if (own != null) return ToInfo(own);

        var sharedVariant = await _db.SelectionVariants.AsNoTracking().FirstOrDefaultAsync(v =>
            v.TenantId == tenantId && v.IsShared && v.Role == (role ?? "") && v.TCode == tCode && v.Name == name, ct);
        return sharedVariant == null ? null : ToInfo(sharedVariant);
    }

    public async Task<List<SelectionVariantInfo>> ListAsync(Guid tenantId, string userId, string? role, string tCode,
        CancellationToken ct = default)
    {
        var roleValue = role ?? "";
        var items = await _db.SelectionVariants.AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.TCode == tCode &&
                        (v.UserId == userId || (v.IsShared && v.Role == roleValue)))
            .OrderBy(v => v.Name)
            .ToListAsync(ct);
        return items.Select(ToInfo).ToList();
    }

    public async Task<bool> DeleteAsync(Guid tenantId, string userId, Guid id, CancellationToken ct = default)
    {
        var entity = await _db.SelectionVariants.FirstOrDefaultAsync(v =>
            v.TenantId == tenantId && v.Id == id, ct);
        if (entity == null || entity.UserId != userId) return false;

        _db.SelectionVariants.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static SelectionVariantInfo ToInfo(SelectionVariantEntity v) => new(v.Id, v.TCode, v.Name,
        v.FilterJson, v.UserId, v.Role, v.IsShared, v.UpdatedAt ?? v.CreatedAt);
}
