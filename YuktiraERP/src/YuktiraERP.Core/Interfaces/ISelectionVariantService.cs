namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Selection screen variants (T7): saved selections per user and role, with
/// Execute (F8), result count and exports handled by the page.
/// </summary>
public interface ISelectionVariantService
{
    /// <summary>Upserts a variant by (tenant, user, T-code, name). Shared variants are visible to a role.</summary>
    Task<Guid> SaveAsync(Guid tenantId, string userId, string? role, string tCode, string name,
        string filterJson, bool shared = false, CancellationToken ct = default);

    /// <summary>The user's own variant first, then a shared variant for the user's role.</summary>
    Task<SelectionVariantInfo?> GetAsync(Guid tenantId, string userId, string? role, string tCode, string name,
        CancellationToken ct = default);

    Task<List<SelectionVariantInfo>> ListAsync(Guid tenantId, string userId, string? role, string tCode,
        CancellationToken ct = default);

    /// <summary>Only the owner can delete their variant.</summary>
    Task<bool> DeleteAsync(Guid tenantId, string userId, Guid id, CancellationToken ct = default);
}

public record SelectionVariantInfo(Guid Id, string TCode, string Name, string FilterJson,
    string OwnerUserId, string Role, bool IsShared, DateTime UpdatedAt);
