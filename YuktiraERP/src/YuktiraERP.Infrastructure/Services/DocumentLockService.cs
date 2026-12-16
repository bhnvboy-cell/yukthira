using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class DocumentLockService : IDocumentLockService
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(30);
    private readonly YuktiraDbContext _db;

    public DocumentLockService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<DocumentLockResult> TryAcquireAsync(Guid tenantId, string documentType, string documentId,
        string lockedBy, Guid? userId = null, TimeSpan? timeout = null)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now.Add(timeout ?? DefaultTimeout);

        var existing = await _db.DocumentLocks
            .Where(l => l.TenantId == tenantId &&
                        l.DocumentType == documentType &&
                        l.DocumentId == documentId &&
                        l.Status == "Locked")
            .OrderByDescending(l => l.LockedAt)
            .FirstOrDefaultAsync();

        if (existing != null)
        {
            if (existing.ExpiresAt > now)
            {
                // Still locked by someone else (or re-lock by same owner extends it).
                if (!string.Equals(existing.LockedBy, lockedBy, StringComparison.OrdinalIgnoreCase))
                {
                    return new DocumentLockResult(false, existing.LockedBy, existing.ExpiresAt,
                        $"Document is locked by {existing.LockedBy} until {existing.ExpiresAt:u}.");
                }

                existing.ExpiresAt = expiresAt;
                existing.UpdatedAt = now;
                await _db.SaveChangesAsync();
                return new DocumentLockResult(true, lockedBy, expiresAt, "Lock renewed.");
            }

            // Expired: take over.
            existing.Status = "Expired";
            existing.ReleasedReason = "Timeout";
            existing.UpdatedAt = now;
        }

        _db.DocumentLocks.Add(new DocumentLockEntity
        {
            TenantId = tenantId,
            DocumentType = documentType,
            DocumentId = documentId,
            LockedBy = lockedBy,
            LockedByUserId = userId,
            LockedAt = now,
            ExpiresAt = expiresAt,
            Status = "Locked"
        });
        await _db.SaveChangesAsync();
        return new DocumentLockResult(true, lockedBy, expiresAt, "Lock acquired.");
    }

    public async Task<bool> ReleaseAsync(Guid tenantId, string documentType, string documentId, string lockedBy,
        bool force = false, string? reason = null)
    {
        var lockEntity = await _db.DocumentLocks
            .Where(l => l.TenantId == tenantId &&
                        l.DocumentType == documentType &&
                        l.DocumentId == documentId &&
                        l.Status == "Locked")
            .OrderByDescending(l => l.LockedAt)
            .FirstOrDefaultAsync();

        if (lockEntity == null) return true; // already unlocked

        if (!force && !string.Equals(lockEntity.LockedBy, lockedBy, StringComparison.OrdinalIgnoreCase))
            return false;

        lockEntity.Status = force ? "Overridden" : "Released";
        lockEntity.ReleasedReason = reason ?? (force ? "Admin override" : "Released by owner");
        lockEntity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<DocumentLockInfo?> GetLockAsync(Guid tenantId, string documentType, string documentId)
    {
        var now = DateTime.UtcNow;
        var lockEntity = await _db.DocumentLocks.AsNoTracking()
            .Where(l => l.TenantId == tenantId &&
                        l.DocumentType == documentType &&
                        l.DocumentId == documentId &&
                        l.Status == "Locked" &&
                        l.ExpiresAt > now)
            .OrderByDescending(l => l.LockedAt)
            .FirstOrDefaultAsync();

        return lockEntity == null
            ? null
            : new DocumentLockInfo(lockEntity.DocumentType, lockEntity.DocumentId, lockEntity.LockedBy,
                lockEntity.LockedByUserId, lockEntity.LockedAt, lockEntity.ExpiresAt);
    }

    public async Task<bool> RenewAsync(Guid tenantId, string documentType, string documentId, string lockedBy, TimeSpan? timeout = null)
    {
        var lockEntity = await _db.DocumentLocks
            .Where(l => l.TenantId == tenantId &&
                        l.DocumentType == documentType &&
                        l.DocumentId == documentId &&
                        l.Status == "Locked")
            .OrderByDescending(l => l.LockedAt)
            .FirstOrDefaultAsync();

        if (lockEntity == null ||
            !string.Equals(lockEntity.LockedBy, lockedBy, StringComparison.OrdinalIgnoreCase))
            return false;

        lockEntity.ExpiresAt = DateTime.UtcNow.Add(timeout ?? DefaultTimeout);
        lockEntity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }
}
