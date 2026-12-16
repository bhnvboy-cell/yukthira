using System.Text.Json;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Caching;

public interface IFieldPolicyCacheService
{
    Task<FieldPolicyResult> GetOrSetAsync(
        string key,
        Actor actor,
        string purpose,
        Func<Task<IReadOnlyDictionary<string, string?>>> factory,
        TimeSpan? ttl = null,
        CancellationToken ct = default);
}

/// <summary>
/// Cache boundary for field-level policy. The cache always stores the canonical, unmasked field
/// set; MASK/OMIT rules are applied on every read for the requesting actor. This prevents a
/// per-role masked result from poisoning data served to other roles.
/// </summary>
public sealed class FieldPolicyCacheService : IFieldPolicyCacheService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IDistributedCacheService _cache;
    private readonly IFieldPolicy _fieldPolicy;

    public FieldPolicyCacheService(IDistributedCacheService cache, IFieldPolicy fieldPolicy)
    {
        _cache = cache;
        _fieldPolicy = fieldPolicy;
    }

    public async Task<FieldPolicyResult> GetOrSetAsync(
        string key,
        Actor actor,
        string purpose,
        Func<Task<IReadOnlyDictionary<string, string?>>> factory,
        TimeSpan? ttl = null,
        CancellationToken ct = default)
    {
        var json = await _cache.GetStringAsync(key);
        Dictionary<string, string?>? canonical = null;
        if (!string.IsNullOrEmpty(json))
            canonical = JsonSerializer.Deserialize<Dictionary<string, string?>>(json, JsonOpts);

        if (canonical is null)
        {
            var fields = await factory();
            canonical = new Dictionary<string, string?>(fields, StringComparer.OrdinalIgnoreCase);
            await _cache.SetStringAsync(
                key,
                JsonSerializer.Serialize(canonical, JsonOpts),
                ttl ?? TimeSpan.FromMinutes(15));
        }

        var payload = canonical.ToDictionary(
            pair => pair.Key,
            pair => (object?)pair.Value,
            StringComparer.OrdinalIgnoreCase);

        return await _fieldPolicy.ApplyAsync(actor, purpose, payload, ct);
    }
}
