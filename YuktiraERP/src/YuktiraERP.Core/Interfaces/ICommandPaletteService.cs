namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Command palette (U8, Ctrl+K): search records, T-codes, modules and actions.
/// Natural-language input is validated server-side before anything executes.
/// </summary>
public interface ICommandPaletteService
{
    Task<List<CommandPaletteEntry>> SearchAsync(Guid tenantId, string? query, int limit = 20,
        CancellationToken ct = default);
}

public record CommandPaletteEntry(string Type, string Code, string Title, string Route, string Icon);
