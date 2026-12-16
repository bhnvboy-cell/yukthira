using System.Security.Claims;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Core.Security;

public enum FieldPolicyDecision
{
    Allow,
    Mask,
    Omit
}

/// <summary>
/// Bridges the HTTP principal to <see cref="IFieldPolicy"/> for GraphQL field resolvers.
/// Resolvers call <see cref="EvaluateAsync"/> before returning a sensitive field and map
/// <see cref="FieldPolicyDecision.Mask"/>/<see cref="FieldPolicyDecision.Omit"/> to null or a
/// placeholder for their GraphQL type.
/// </summary>
public static class GraphQlFieldPolicy
{
    public const string Purpose = "graphql";

    public static Actor BuildActor(ClaimsPrincipal? user)
    {
        var tenantClaim = user?.FindFirst("tenant_id")?.Value ?? user?.FindFirst("TenantId")?.Value;
        var tenantId = Guid.TryParse(tenantClaim, out var tenant) ? tenant : Guid.Empty;

        var userIdClaim = user?.FindFirst("sub")?.Value ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var userId = Guid.TryParse(userIdClaim, out var uid) ? uid : Guid.Empty;

        var username = user?.Identity?.Name ?? "anonymous";
        var roles = user is null
            ? Array.Empty<string>()
            : user.FindAll(ClaimTypes.Role).Select(c => c.Value)
                .Concat(user.FindAll("role").Select(c => c.Value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        return new Actor(tenantId, userId, username, roles);
    }

    public static async Task<FieldPolicyDecision> EvaluateAsync(
        IFieldPolicy policy,
        ClaimsPrincipal? user,
        string fieldName,
        object? value,
        CancellationToken ct = default)
    {
        var actor = BuildActor(user);
        if (actor.TenantId == Guid.Empty)
            return FieldPolicyDecision.Allow;

        var payload = new Dictionary<string, object?> { [fieldName] = value };
        var result = await policy.ApplyAsync(actor, Purpose, payload, ct);

        if (result.OmittedFields.Any(f => string.Equals(f, fieldName, StringComparison.OrdinalIgnoreCase)))
            return FieldPolicyDecision.Omit;
        if (result.MaskedFields.Any(f => string.Equals(f, fieldName, StringComparison.OrdinalIgnoreCase)))
            return FieldPolicyDecision.Mask;

        return FieldPolicyDecision.Allow;
    }
}
