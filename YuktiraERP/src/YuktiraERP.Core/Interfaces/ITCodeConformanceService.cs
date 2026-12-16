namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// T-code conformance report (S7/T1): for every T-code, its declared page type,
/// the buttons the catalog requires, and which are actually implemented by the
/// page. Pages register their rendered button codes; unregistered pages are
/// reported as Pending, never as conformant.
/// </summary>
public interface ITCodeConformanceService
{
    Task<List<TCodeConformanceRow>> GetReportAsync(CancellationToken ct = default, Guid? tenantId = null);
    void RegisterImplementedButtons(string tCode, IEnumerable<string> buttonCodes);
}

public record TCodeConformanceRow(string Code, string Name, string PageType, string PrimaryAction,
    int RequiredButtons, int ImplementedButtons, string Status);
