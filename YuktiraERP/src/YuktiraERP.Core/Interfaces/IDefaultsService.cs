namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Defaults and derivation (E3): proposes field defaults from master data and
/// determination rules, always with a visible trace of where each value came
/// from ("Payment terms from vendor V-1"). Values are suggestions for the entry
/// screen, never silently applied.
/// </summary>
public interface IDefaultsService
{
    Task<List<DefaultValue>> GetDefaultsAsync(Guid tenantId, string documentType, string partnerCode,
        string? materialCode = null, CancellationToken ct = default);
}

public record DefaultValue(string Field, string Value, string Source);
