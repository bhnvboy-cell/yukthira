using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Security;

public interface IOrgAuthorizationService
{
    Task<bool> IsAuthorizedAsync(
        Guid tenantId,
        string role,
        string? username,
        string? companyCode = null,
        string? plant = null,
        string? warehouse = null,
        string? costCenter = null,
        string? salesOrg = null,
        CancellationToken ct = default);

    Task<HashSet<string>> GetMaskedFieldsAsync(Guid tenantId, string role, string? username, CancellationToken ct = default);

    IDictionary<string, object?> ApplyFieldMasking(IDictionary<string, object?> payload, IReadOnlySet<string> maskedFields);
}

public class OrgAuthorizationService : IOrgAuthorizationService
{
    private readonly YuktiraDbContext _db;

    public OrgAuthorizationService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<bool> IsAuthorizedAsync(
        Guid tenantId,
        string role,
        string? username,
        string? companyCode = null,
        string? plant = null,
        string? warehouse = null,
        string? costCenter = null,
        string? salesOrg = null,
        CancellationToken ct = default)
    {
        if (string.Equals(role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase))
            return true;

        var rules = await _db.OrgAuthorizationRules
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive &&
                        (r.RoleName == role || (username != null && r.Username == username)))
            .ToListAsync(ct);

        if (rules.Count == 0)
            return true; // No explicit org restriction configured for this role

        return rules.Any(r =>
            Matches(r.CompanyCode, companyCode) &&
            Matches(r.Plant, plant) &&
            Matches(r.Warehouse, warehouse) &&
            Matches(r.CostCenter, costCenter) &&
            Matches(r.SalesOrg, salesOrg));
    }

    public async Task<HashSet<string>> GetMaskedFieldsAsync(Guid tenantId, string role, string? username, CancellationToken ct = default)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.Equals(role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase))
            return result;

        var rules = await _db.OrgAuthorizationRules
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive &&
                        (r.RoleName == role || (username != null && r.Username == username)) &&
                        !string.IsNullOrEmpty(r.MaskedFieldsCsv))
            .Select(r => r.MaskedFieldsCsv)
            .ToListAsync(ct);

        foreach (var csv in rules)
        {
            foreach (var f in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                result.Add(f);
        }

        return result;
    }

    public IDictionary<string, object?> ApplyFieldMasking(IDictionary<string, object?> payload, IReadOnlySet<string> maskedFields)
    {
        if (maskedFields.Count == 0) return payload;
        var copy = new Dictionary<string, object?>(payload, StringComparer.OrdinalIgnoreCase);
        foreach (var key in copy.Keys.ToList())
        {
            if (maskedFields.Contains(key))
                copy[key] = "***MASKED***";
        }
        return copy;
    }

    private static bool Matches(string ruleValue, string? requestedValue)
    {
        if (string.IsNullOrWhiteSpace(requestedValue) || ruleValue == "*")
            return true;
        return string.Equals(ruleValue, requestedValue, StringComparison.OrdinalIgnoreCase);
    }
}
