using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Infrastructure.Caching;

namespace YuktiraERP.Tests;

public class Phase1PerformanceTests
{
    [Fact]
    public async Task MasterDataCacheService_CachesAndInvalidatesExplicitly()
    {
        var memCache = new MemoryCacheFallbackService(NullLogger<MemoryCacheFallbackService>.Instance);
        var svc = new MasterDataCacheService(memCache);
        var tenantId = Guid.NewGuid();
        var calls = 0;

        var first = await svc.GetOrSetAsync($"md:materials:{tenantId}", () =>
        {
            calls++;
            return Task.FromResult(new[] { "FG-001", "RM-001" });
        });

        var second = await svc.GetOrSetAsync($"md:materials:{tenantId}", () =>
        {
            calls++;
            return Task.FromResult(new[] { "SHOULD-NOT-RUN" });
        });

        Assert.Equal(1, calls);
        Assert.Equal(first, second);

        await svc.InvalidateMaterialAsync(tenantId);

        var third = await svc.GetOrSetAsync($"md:materials:{tenantId}", () =>
        {
            calls++;
            return Task.FromResult(new[] { "FG-002" });
        });

        Assert.Equal(2, calls);
        Assert.Equal(new[] { "FG-002" }, third);
    }
}
