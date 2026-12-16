namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Drafts (E7): save, park, resume, hand over, expire. Drafts never post to
/// stock or ledger; resuming a draft returns the editable payload only.
/// </summary>
public interface IDraftService
{
    /// <summary>Saves a new draft (draftId null) or updates the owner's existing draft.</summary>
    Task<DraftInfo> SaveDraftAsync(Guid tenantId, string documentType, string userId, string title,
        string payloadJson, Guid? draftId = null, CancellationToken ct = default);

    Task<DraftInfo?> GetDraftAsync(Guid tenantId, Guid draftId, CancellationToken ct = default);

    Task<List<DraftInfo>> ListDraftsAsync(Guid tenantId, string userId, string? documentType = null,
        CancellationToken ct = default);

    Task<bool> DiscardDraftAsync(Guid tenantId, Guid draftId, string userId, CancellationToken ct = default);

    /// <summary>Hands a draft to another user (the original owner loses edit access).</summary>
    Task<DraftInfo?> HandOverAsync(Guid tenantId, Guid draftId, string fromUser, string toUser,
        CancellationToken ct = default);

    /// <summary>Marks drafts past their expiry date as Expired. Returns the count.</summary>
    Task<int> ExpireDraftsAsync(Guid tenantId, DateTime asOfUtc, CancellationToken ct = default);
}

public record DraftInfo(Guid Id, string DocumentType, string Title, string OwnerUserId, string PayloadJson,
    string Status, DateTime ExpiresAtUtc, int Version, string HandedOverTo, DateTime UpdatedAt);
