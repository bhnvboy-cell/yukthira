using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class CommandPaletteService : ICommandPaletteService
{
    private readonly YuktiraDbContext _db;
    private readonly IModuleCatalog _catalog;

    public CommandPaletteService(YuktiraDbContext db, IModuleCatalog catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    public async Task<List<CommandPaletteEntry>> SearchAsync(Guid tenantId, string? query, int limit = 20,
        CancellationToken ct = default)
    {
        var q = (query ?? "").Trim();
        var take = Math.Clamp(limit, 1, 50);
        var results = new List<CommandPaletteEntry>();

        // T-codes (primary navigation entries).
        var tcodeQuery = _db.TransactionCodes.AsNoTracking().Where(t => t.Status == "Active");
        if (q.Length > 0)
        {
            var qLower = q.ToLowerInvariant();
            tcodeQuery = tcodeQuery.Where(t =>
                t.Code.ToLower().Contains(qLower) || t.Name.ToLower().Contains(qLower));
        }
        results.AddRange(await tcodeQuery
            .OrderBy(t => t.SortOrder)
            .Take(take)
            .Select(t => new CommandPaletteEntry("TCode", t.Code, t.Name, t.Route, t.Icon))
            .ToListAsync(ct));

        // Modules.
        var modules = _catalog.Modules
            .Where(m => q.Length == 0 ||
                        m.Code.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        m.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(take)
            .Select(m => new CommandPaletteEntry("Module", m.Code, m.Name, m.BaseRoute, m.Icon));
        results.AddRange(modules);

        return results.Take(take).ToList();
    }
}
