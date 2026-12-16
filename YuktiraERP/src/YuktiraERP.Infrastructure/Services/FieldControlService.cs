using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class FieldControlService : IFieldControlService
{
    private readonly YuktiraDbContext _db;

    public FieldControlService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<FieldControlSet> GetStatesAsync(Guid tenantId, string role, string documentType,
        CancellationToken ct = default)
    {
        var rules = await _db.DocumentFieldControls.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.DocumentType == documentType &&
                        (r.Role == role || r.Role == "*"))
            .OrderByDescending(r => r.Role == "*") // wildcard first, specific role last (wins)
            .ToListAsync(ct);

        var set = new FieldControlSet();
        foreach (var rule in rules)
        {
            // Later (specific) rules override wildcard rules.
            set.Fields[rule.FieldName] = Enum.TryParse<FieldState>(rule.State, ignoreCase: true, out var state)
                ? state
                : FieldState.Optional;
        }
        return set;
    }

    public async Task<List<ValidationIssue>> ValidateAsync(Guid tenantId, string role, string documentType,
        IReadOnlyDictionary<string, string?> submitted,
        IReadOnlyDictionary<string, string?>? original = null,
        CancellationToken ct = default)
    {
        var states = await GetStatesAsync(tenantId, role, documentType, ct);
        var issues = new List<ValidationIssue>();

        foreach (var (field, state) in states.Fields)
        {
            submitted.TryGetValue(field, out var value);
            string? previous = null;
            original?.TryGetValue(field, out previous);

            switch (state)
            {
                case FieldState.Required when string.IsNullOrWhiteSpace(value):
                    issues.Add(new ValidationIssue("FC001", field,
                        $"Field '{field}' is required for {documentType} (role {role}).",
                        "document_field_controls.required"));
                    break;

                case FieldState.Hidden when !string.IsNullOrWhiteSpace(value):
                    issues.Add(new ValidationIssue("FC002", field,
                        $"Field '{field}' is hidden for {documentType} (role {role}) and must not be supplied.",
                        "document_field_controls.hidden"));
                    break;

                case FieldState.ReadOnly when original != null && value != previous:
                    issues.Add(new ValidationIssue("FC003", field,
                        $"Field '{field}' is read-only for {documentType} (role {role}) and cannot be changed.",
                        "document_field_controls.readonly"));
                    break;
            }
        }

        return issues;
    }

    public async Task EnsureValidAsync(Guid tenantId, string role, string documentType,
        IReadOnlyDictionary<string, string?> submitted,
        IReadOnlyDictionary<string, string?>? original = null,
        CancellationToken ct = default)
    {
        var issues = await ValidateAsync(tenantId, role, documentType, submitted, original, ct);
        if (issues.Count > 0)
            throw new FieldControlViolationException(issues);
    }
}
