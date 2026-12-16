using System.Collections.Concurrent;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>Process-wide button registrations per T-code. Injectable so tests stay isolated.</summary>
public class ButtonRegistrationStore
{
    private readonly ConcurrentDictionary<string, HashSet<string>> _implemented =
        new(StringComparer.OrdinalIgnoreCase);

    public void Register(string tCode, IEnumerable<string> buttonCodes)
    {
        if (string.IsNullOrWhiteSpace(tCode)) return;
        var set = _implemented.GetOrAdd(tCode.Trim(), _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        lock (set)
        {
            foreach (var code in buttonCodes) set.Add(code);
        }
    }

    public int CountFor(string tCode) =>
        _implemented.TryGetValue(tCode, out var set) ? set.Count : 0;
}

public class TCodeConformanceService : ITCodeConformanceService
{
    public static readonly ButtonRegistrationStore Shared = new();

    private readonly ITransactionCodeService _transactionCodes;
    private readonly ButtonRegistrationStore _store;

    public TCodeConformanceService(ITransactionCodeService transactionCodes, ButtonRegistrationStore? store = null)
    {
        _transactionCodes = transactionCodes;
        _store = store ?? Shared;
    }

    public void RegisterImplementedButtons(string tCode, IEnumerable<string> buttonCodes) =>
        _store.Register(tCode, buttonCodes);

    public async Task<List<TCodeConformanceRow>> GetReportAsync(CancellationToken ct = default, Guid? tenantId = null)
    {
        var codes = await _transactionCodes.GetAllAsync();
        var rows = new List<TCodeConformanceRow>(codes.Count);

        foreach (var tcode in codes)
        {
            var pageType = Enum.TryParse<TCodePageType>(tcode.PageType, ignoreCase: true, out var parsed)
                ? parsed
                : TCodePageType.CreateChange;

            var required = StandardButtonCatalog.StandardToolbar.Select(b => b.Code)
                .Concat(StandardButtonCatalog.ForPageType(pageType).Select(b => b.Code))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var implemented = _store.CountFor(tcode.Code);
            var status = implemented == 0 ? "Pending"
                : implemented >= required.Count ? "Conformant"
                : "Partial";

            rows.Add(new TCodeConformanceRow(tcode.Code, tcode.Name, pageType.ToString(),
                StandardButtonCatalog.PrimaryAction(pageType), required.Count, implemented, status));
        }

        return rows;
    }
}
