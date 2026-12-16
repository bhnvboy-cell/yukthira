using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class ExceptionWorklistService : IExceptionWorklistService
{
    private readonly YuktiraDbContext _db;

    public ExceptionWorklistService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<ExceptionItem> RaiseAsync(Guid tenantId, string exceptionKey, string exceptionType,
        string severity, string sourceModule, string documentType, string documentId,
        string description, string owner = "")
    {
        if (string.IsNullOrWhiteSpace(exceptionKey))
            throw new ArgumentException("Exception key is required.", nameof(exceptionKey));

        var existing = await _db.ExceptionWorklistItems
            .FirstOrDefaultAsync(i =>
                i.TenantId == tenantId &&
                i.ExceptionKey == exceptionKey &&
                (i.Status == "Open" || i.Status == "InProgress"));
        if (existing != null)
            return ToItem(existing);

        var entity = new ExceptionWorklistItemEntity
        {
            TenantId = tenantId,
            ExceptionKey = exceptionKey,
            ExceptionType = exceptionType,
            Severity = severity,
            SourceModule = sourceModule,
            DocumentType = documentType,
            DocumentId = documentId,
            Description = description,
            Owner = owner,
            Status = "Open"
        };
        _db.ExceptionWorklistItems.Add(entity);
        await _db.SaveChangesAsync();
        return ToItem(entity);
    }

    public async Task<List<ExceptionItem>> ListAsync(Guid tenantId, string? status = null, string? module = null)
    {
        var query = _db.ExceptionWorklistItems.AsNoTracking().Where(i => i.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(i => i.Status == status);
        if (!string.IsNullOrWhiteSpace(module)) query = query.Where(i => i.SourceModule == module);
        var items = await query.OrderByDescending(i => i.CreatedAt).ToListAsync();
        return items.Select(ToItem).ToList();
    }

    public async Task<bool> ResolveAsync(Guid tenantId, Guid itemId, string resolution, string actor)
    {
        var item = await _db.ExceptionWorklistItems
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Id == itemId);
        if (item == null) return false;

        item.Status = "Resolved";
        item.Resolution = $"{resolution} (by {actor})";
        item.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> RecordRetryAsync(Guid tenantId, Guid itemId, string actor)
    {
        var item = await _db.ExceptionWorklistItems
            .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Id == itemId);
        if (item == null) return false;

        item.RetryCount++;
        item.LastRetriedAtUtc = DateTime.UtcNow;
        item.Status = "InProgress";
        item.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    private static ExceptionItem ToItem(ExceptionWorklistItemEntity e) => new(
        e.Id, e.ExceptionKey, e.ExceptionType, e.Severity, e.SourceModule, e.DocumentType,
        e.DocumentId, e.Description, e.Owner, e.Status, e.RetryCount, e.LastRetriedAtUtc,
        e.Resolution, e.CreatedAt);
}
