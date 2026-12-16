using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public sealed class EnterpriseIdentityService : IEnterpriseAuthorizationService, IFieldPolicy, IStepUpChallengeService
{
    private readonly YuktiraDbContext _db;
    private readonly ConcurrentDictionary<(Guid TenantId, string Purpose), IReadOnlyList<FieldPolicyEntity>> _fieldPolicyCache = new();

    public EnterpriseIdentityService(YuktiraDbContext db) => _db = db;

    private static readonly string[] ScopeDimensions = { "company", "plant", "warehouse", "costcenter", "salesorg" };

    private async Task<IReadOnlyList<FieldPolicyEntity>> LoadFieldPoliciesAsync(
        Guid tenantId,
        string purpose,
        CancellationToken ct)
    {
        var key = (tenantId, purpose);
        if (_fieldPolicyCache.TryGetValue(key, out var cached))
            return cached;

        var policies = await _db.FieldPolicies.AsNoTracking()
            .Where(p => p.TenantId == tenantId && (p.Purpose == purpose || p.Purpose == "*"))
            .ToListAsync(ct);

        _fieldPolicyCache[key] = policies;
        return policies;
    }

    public async Task<AuthorizationDecision> AuthorizeAsync(
        Actor actor,
        string permissionKey,
        ResourceScope scope,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(permissionKey))
            return new AuthorizationDecision(false, "Permission key is required.");
        if (actor.Roles.Count == 0)
            return new AuthorizationDecision(false, "Actor has no roles assigned.");

        var roleSet = actor.Roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var grants = await _db.RolePermissionEntities.AsNoTracking()
            .Where(r => r.TenantId == actor.TenantId && r.PermissionKey == permissionKey)
            .ToListAsync(ct);
        grants = grants.Where(g => roleSet.Contains(g.Role)).ToList();

        if (grants.Count == 0)
            return new AuthorizationDecision(false, "No role grants the requested permission.");

        // Explicit deny wins over any allow.
        if (grants.Any(g => string.Equals(g.Effect, "DENY", StringComparison.OrdinalIgnoreCase)))
            return new AuthorizationDecision(false, "Explicit role deny.");

        if (!grants.Any(g => string.Equals(g.Effect, "ALLOW", StringComparison.OrdinalIgnoreCase)))
            return new AuthorizationDecision(false, "No matching allow grant.");

        var assignments = await _db.OrgAssignments.AsNoTracking()
            .Where(a => a.TenantId == actor.TenantId && a.UserId == actor.UserId)
            .ToListAsync(ct);

        if (assignments.Count > 0)
        {
            foreach (var (dimension, value) in ScopeValues(scope))
            {
                if (value == null) continue;
                var dimAssigns = assignments
                    .Where(a => string.Equals(a.Dimension, dimension, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (dimAssigns.Count == 0) continue;
                var matched = dimAssigns.Any(a =>
                    string.Equals(a.Value, value, StringComparison.OrdinalIgnoreCase) ||
                    (a.IncludeDescendants && value.StartsWith(a.Value, StringComparison.OrdinalIgnoreCase)));
                if (!matched)
                    return new AuthorizationDecision(false, $"Actor is outside the assigned {dimension} scope.");
            }
        }

        var rules = await _db.PolicyRules.AsNoTracking()
            .Where(r => r.TenantId == actor.TenantId && r.PermissionKey == permissionKey)
            .OrderBy(r => r.Priority)
            .ToListAsync(ct);

        var requiresStepUp = false;
        foreach (var rule in rules)
        {
            if (!MatchesCondition(rule.ConditionJson, scope)) continue;
            if (string.Equals(rule.Effect, "Deny", StringComparison.OrdinalIgnoreCase))
                return new AuthorizationDecision(false, "Denied by policy rule.");
            if (string.Equals(rule.Effect, "RequireStepUp", StringComparison.OrdinalIgnoreCase))
                requiresStepUp = true;
        }

        return new AuthorizationDecision(true, "Allowed", requiresStepUp);
    }

    public async Task<FieldPolicyResult> ApplyAsync(
        Actor actor,
        string purpose,
        IReadOnlyDictionary<string, object?> payload,
        CancellationToken ct = default)
    {
        var roles = actor.Roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var policies = await LoadFieldPoliciesAsync(actor.TenantId, purpose, ct);

        var result = new Dictionary<string, object?>();
        var masked = new List<string>();
        var omitted = new List<string>();

        foreach (var (field, value) in payload)
        {
            var applicable = policies.Where(p =>
                string.Equals(p.FieldName, field, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrEmpty(p.Role) || roles.Contains(p.Role))).ToList();

            if (applicable.Any(p => string.Equals(p.Effect, "OMIT", StringComparison.OrdinalIgnoreCase)))
            {
                omitted.Add(field);
                continue;
            }
            if (applicable.Any(p => string.Equals(p.Effect, "MASK", StringComparison.OrdinalIgnoreCase)))
            {
                result[field] = "***MASKED***";
                masked.Add(field);
                continue;
            }
            result[field] = value;
        }

        return new FieldPolicyResult(result, masked, omitted);
    }

    public async Task<StepUpChallenge> IssueAsync(
        Actor actor,
        string action,
        string audience,
        TimeSpan? ttl = null,
        CancellationToken ct = default)
    {
        var challengeId = Guid.NewGuid().ToString("N");
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var expires = DateTime.UtcNow.Add(ttl ?? TimeSpan.FromMinutes(5));

        _db.StepUpChallenges.Add(new StepUpChallengeEntity
        {
            TenantId = actor.TenantId,
            UserId = actor.UserId,
            ChallengeId = challengeId,
            Nonce = nonce,
            Action = action,
            Audience = audience,
            ExpiresAtUtc = expires,
            Status = "Pending"
        });
        await _db.SaveChangesAsync(ct);
        return new StepUpChallenge(challengeId, nonce, action, audience, expires);
    }

    public async Task<bool> ConsumeAsync(
        Actor actor,
        string action,
        string challengeId,
        string nonce,
        CancellationToken ct = default)
    {
        var challenge = await _db.StepUpChallenges
            .FirstOrDefaultAsync(c => c.TenantId == actor.TenantId
                                      && c.UserId == actor.UserId
                                      && c.ChallengeId == challengeId, ct);
        if (challenge == null) return false;
        if (!string.Equals(challenge.Action, action, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(challenge.Nonce, nonce, StringComparison.Ordinal)) return false;
        if (challenge.ConsumedAtUtc != null) return false;
        if (challenge.ExpiresAtUtc < DateTime.UtcNow) return false;

        challenge.ConsumedAtUtc = DateTime.UtcNow;
        challenge.Status = "Consumed";
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static IEnumerable<(string Dimension, string? Value)> ScopeValues(ResourceScope scope)
    {
        yield return ("company", scope.CompanyCode);
        yield return ("plant", scope.Plant);
        yield return ("warehouse", scope.Warehouse);
        yield return ("costcenter", scope.CostCenter);
        yield return ("salesorg", scope.SalesOrg);
    }

    private static bool MatchesCondition(string conditionJson, ResourceScope scope)
    {
        if (string.IsNullOrWhiteSpace(conditionJson) || conditionJson == "{}") return true;
        try
        {
            using var doc = JsonDocument.Parse(conditionJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var dim = prop.Name.ToLowerInvariant();
                if (!ScopeDimensions.Contains(dim)) return false;
                var actual = dim switch
                {
                    "company" => scope.CompanyCode,
                    "plant" => scope.Plant,
                    "warehouse" => scope.Warehouse,
                    "costcenter" => scope.CostCenter,
                    "salesorg" => scope.SalesOrg,
                    _ => null
                };
                if (actual == null) return false;
                if (prop.Value.ValueKind == JsonValueKind.Array)
                {
                    if (!prop.Value.EnumerateArray().Any(v =>
                            string.Equals(v.GetString(), actual, StringComparison.OrdinalIgnoreCase))) return false;
                }
                else if (!string.Equals(prop.Value.GetString(), actual, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
