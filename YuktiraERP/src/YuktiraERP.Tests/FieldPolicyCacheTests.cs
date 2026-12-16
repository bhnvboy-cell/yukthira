using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Caching;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class FieldPolicyCacheTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"fieldpolicy_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static IReadOnlyDictionary<string, string?> Canonical() =>
        new Dictionary<string, string?>
        {
            ["taxId"] = "300000000000003",
            ["creditLimit"] = "5000",
            ["name"] = "Acme"
        };

    [Fact]
    public async Task MaskedRead_DoesNotPoisonCanonicalCacheUsedByOtherRoles()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.FieldPolicies.AddRange(
            new FieldPolicyEntity
            {
                TenantId = tenantId,
                FieldName = "taxId",
                Purpose = "export",
                Effect = "MASK",
                Role = "viewer"
            },
            new FieldPolicyEntity
            {
                TenantId = tenantId,
                FieldName = "creditLimit",
                Purpose = "export",
                Effect = "OMIT",
                Role = "viewer"
            });
        await db.SaveChangesAsync();

        var cache = new FieldPolicyCacheService(
            new MemoryCacheFallbackService(NullLogger<MemoryCacheFallbackService>.Instance),
            new EnterpriseIdentityService(db));
        var calls = 0;
        Task<IReadOnlyDictionary<string, string?>> Factory()
        {
            calls++;
            return Task.FromResult(Canonical());
        }

        var viewer = new Actor(tenantId, Guid.NewGuid(), "viewer", new[] { "viewer" });
        var admin = new Actor(tenantId, Guid.NewGuid(), "admin", new[] { "admin" });

        var masked = await cache.GetOrSetAsync("customer:1", viewer, "export", Factory);
        Assert.Equal(1, calls);
        Assert.Equal("***MASKED***", masked.Payload["taxId"]);
        Assert.False(masked.Payload.ContainsKey("creditLimit"));
        Assert.Contains("taxId", masked.MaskedFields);
        Assert.Contains("creditLimit", masked.OmittedFields);

        var unmasked = await cache.GetOrSetAsync("customer:1", admin, "export", Factory);
        Assert.Equal(1, calls);
        Assert.Equal("300000000000003", unmasked.Payload["taxId"]);
        Assert.Equal("5000", unmasked.Payload["creditLimit"]);
        Assert.Empty(unmasked.MaskedFields);
        Assert.Empty(unmasked.OmittedFields);
    }

    [Fact]
    public async Task PoliciesAreScopedByPurpose()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.FieldPolicies.Add(new FieldPolicyEntity
        {
            TenantId = tenantId,
            FieldName = "taxId",
            Purpose = "export",
            Effect = "MASK",
            Role = "viewer"
        });
        await db.SaveChangesAsync();

        var cache = new FieldPolicyCacheService(
            new MemoryCacheFallbackService(NullLogger<MemoryCacheFallbackService>.Instance),
            new EnterpriseIdentityService(db));
        var viewer = new Actor(tenantId, Guid.NewGuid(), "viewer", new[] { "viewer" });

        var read = await cache.GetOrSetAsync(
            "customer:2",
            viewer,
            "screen",
            () => Task.FromResult(Canonical()));

        Assert.Equal("300000000000003", read.Payload["taxId"]);
        Assert.Empty(read.MaskedFields);
    }
}
