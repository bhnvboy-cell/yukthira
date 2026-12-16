namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Pessimistic document locking for change mode (X4). A document can be locked
/// by one user at a time with a timeout. Optimistic Version checks remain in
/// addition to this lock.
/// </summary>
public interface IDocumentLockService
{
    /// <summary>
    /// Attempts to acquire a lock. Returns a result describing success or the
    /// conflicting lock owner. Expired locks are taken over automatically.
    /// </summary>
    Task<DocumentLockResult> TryAcquireAsync(Guid tenantId, string documentType, string documentId,
        string lockedBy, Guid? userId = null, TimeSpan? timeout = null);

    /// <summary>Releases the lock if owned by the given user (or unconditionally for admin override with reason).</summary>
    Task<bool> ReleaseAsync(Guid tenantId, string documentType, string documentId, string lockedBy,
        bool force = false, string? reason = null);

    /// <summary>Returns the active lock for a document, or null if unlocked/expired.</summary>
    Task<DocumentLockInfo?> GetLockAsync(Guid tenantId, string documentType, string documentId);

    /// <summary>Extends an owned lock.</summary>
    Task<bool> RenewAsync(Guid tenantId, string documentType, string documentId, string lockedBy, TimeSpan? timeout = null);
}

public record DocumentLockResult(bool Acquired, string? LockedBy, DateTime? ExpiresAt, string Message);

public record DocumentLockInfo(string DocumentType, string DocumentId, string LockedBy, Guid? LockedByUserId,
    DateTime LockedAt, DateTime ExpiresAt);
