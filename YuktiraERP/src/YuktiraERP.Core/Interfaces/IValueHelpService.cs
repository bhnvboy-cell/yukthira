namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Value help (E2): server-side searchable lists per domain kind, with recent
/// and favorite entries per user. One implementation shared by every screen.
/// </summary>
public interface IValueHelpService
{
    Task<List<ValueHelpItem>> SearchAsync(Guid tenantId, string kind, string? query = null,
        int limit = 20, CancellationToken ct = default);

    Task RecordUsageAsync(Guid tenantId, string userId, string kind, string value,
        string label = "", CancellationToken ct = default);

    Task<List<ValueHelpItem>> GetRecentAsync(Guid tenantId, string userId, string kind, int count = 10);

    Task<List<ValueHelpItem>> GetFavoritesAsync(Guid tenantId, string userId, string kind);

    Task<bool> ToggleFavoriteAsync(Guid tenantId, string userId, string kind, string value,
        string label = "", CancellationToken ct = default);
}

public record ValueHelpItem(string Value, string Label, string Name, string Extra, bool IsFavorite = false);
