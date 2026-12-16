using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class DraftService : IDraftService
{
    private readonly YuktiraDbContext _db;

    public DraftService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<DraftInfo> SaveDraftAsync(Guid tenantId, string documentType, string userId, string title,
        string payloadJson, Guid? draftId = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("User is required for a draft.", nameof(userId));

        DraftDocumentEntity entity;
        if (draftId.HasValue)
        {
            entity = await _db.DraftDocuments.FirstOrDefaultAsync(d =>
                d.TenantId == tenantId && d.Id == draftId.Value, ct)
                ?? throw new InvalidOperationException($"Draft {draftId} not found.");

            if (entity.OwnerUserId != userId)
                throw new UnauthorizedAccessException("Only the draft owner can change it.");
            if (entity.Status == "Expired")
                throw new InvalidOperationException("Draft has expired.");

            entity.PayloadJson = payloadJson;
            entity.Title = title;
            // Version is incremented by YuktiraDbContext on save (optimistic concurrency).
            entity.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            entity = new DraftDocumentEntity
            {
                TenantId = tenantId,
                DocumentType = documentType,
                Title = title,
                OwnerUserId = userId,
                PayloadJson = payloadJson,
                Status = "Draft",
                ExpiresAtUtc = DateTime.UtcNow.AddDays(30)
            };
            _db.DraftDocuments.Add(entity);
        }

        await _db.SaveChangesAsync(ct);
        return ToInfo(entity);
    }

    public async Task<DraftInfo?> GetDraftAsync(Guid tenantId, Guid draftId, CancellationToken ct = default)
    {
        var entity = await _db.DraftDocuments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == draftId, ct);
        return entity == null ? null : ToInfo(entity);
    }

    public async Task<List<DraftInfo>> ListDraftsAsync(Guid tenantId, string userId, string? documentType = null,
        CancellationToken ct = default)
    {
        var query = _db.DraftDocuments.AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.OwnerUserId == userId && d.Status != "Discarded");
        if (!string.IsNullOrWhiteSpace(documentType))
            query = query.Where(d => d.DocumentType == documentType);

        return (await query.OrderByDescending(d => d.UpdatedAt ?? d.CreatedAt).ToListAsync(ct))
            .Select(ToInfo).ToList();
    }

    public async Task<bool> DiscardDraftAsync(Guid tenantId, Guid draftId, string userId, CancellationToken ct = default)
    {
        var entity = await _db.DraftDocuments.FirstOrDefaultAsync(d =>
            d.TenantId == tenantId && d.Id == draftId, ct);
        if (entity == null || entity.OwnerUserId != userId) return false;

        entity.Status = "Discarded";
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<DraftInfo?> HandOverAsync(Guid tenantId, Guid draftId, string fromUser, string toUser,
        CancellationToken ct = default)
    {
        var entity = await _db.DraftDocuments.FirstOrDefaultAsync(d =>
            d.TenantId == tenantId && d.Id == draftId, ct);
        if (entity == null || entity.OwnerUserId != fromUser) return null;

        entity.OwnerUserId = toUser;
        entity.HandedOverTo = toUser;
        entity.Status = "HandedOver";
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return ToInfo(entity);
    }

    public async Task<int> ExpireDraftsAsync(Guid tenantId, DateTime asOfUtc, CancellationToken ct = default)
    {
        var expired = await _db.DraftDocuments
            .Where(d => d.TenantId == tenantId && d.Status != "Expired" && d.Status != "Discarded" &&
                        d.ExpiresAtUtc <= asOfUtc)
            .ToListAsync(ct);
        foreach (var d in expired)
        {
            d.Status = "Expired";
            d.UpdatedAt = asOfUtc;
        }
        if (expired.Count > 0) await _db.SaveChangesAsync(ct);
        return expired.Count;
    }

    private static DraftInfo ToInfo(DraftDocumentEntity e) => new(e.Id, e.DocumentType, e.Title, e.OwnerUserId,
        e.PayloadJson, e.Status, e.ExpiresAtUtc, e.Version, e.HandedOverTo, e.UpdatedAt ?? e.CreatedAt);
}
