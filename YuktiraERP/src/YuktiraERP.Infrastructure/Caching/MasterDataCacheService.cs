using System.Text.Json;

namespace YuktiraERP.Infrastructure.Caching;

public interface IMasterDataCacheService
{
    Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null);
    Task InvalidateAsync(string key);
    Task InvalidateTenantConfigAsync(Guid tenantId);
    Task InvalidateUserPermissionsAsync(Guid userId, Guid? tenantId);
    Task InvalidateMaterialAsync(Guid tenantId, string? code = null);
}

public class MasterDataCacheService : IMasterDataCacheService
{
    private readonly IDistributedCacheService _cache;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public MasterDataCacheService(IDistributedCacheService cache)
    {
        _cache = cache;
    }

    public async Task<T?> GetOrSetAsync<T>(string key, Func<Task<T>> factory, TimeSpan? ttl = null)
    {
        var cached = await _cache.GetStringAsync(key);
        if (!string.IsNullOrEmpty(cached))
        {
            return JsonSerializer.Deserialize<T>(cached, JsonOpts);
        }

        var value = await factory();
        if (value != null)
        {
            await _cache.SetStringAsync(key, JsonSerializer.Serialize(value, JsonOpts), ttl ?? TimeSpan.FromMinutes(15));
        }
        return value;
    }

    public Task InvalidateAsync(string key) => _cache.RemoveAsync(key);

    public Task InvalidateTenantConfigAsync(Guid tenantId)
        => _cache.RemoveAsync($"tenant:config:{tenantId}");

    public Task InvalidateUserPermissionsAsync(Guid userId, Guid? tenantId)
        => _cache.RemoveAsync($"auth:perms:{tenantId ?? Guid.Empty}:{userId}");

    public async Task InvalidateMaterialAsync(Guid tenantId, string? code = null)
    {
        await _cache.RemoveAsync($"md:materials:{tenantId}");
        if (!string.IsNullOrWhiteSpace(code))
            await _cache.RemoveAsync($"md:material:{tenantId}:{code}");
    }
}
