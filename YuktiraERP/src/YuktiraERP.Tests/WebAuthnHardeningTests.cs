using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Tests;

public class WebAuthnHardeningTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"webauthn_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static MfaHardeningService CreateService(YuktiraDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "test-signing-key-for-webauthn-tests-only-32chars"
            })
            .Build();
        return new MfaHardeningService(db, config);
    }

    [Fact]
    public async Task VerifyAssertion_AcceptsIncreasingCounterAndPersistsIt()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk", "Laptop");

        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 1));
        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 2));

        var stored = await db.WebAuthnCredentials.SingleAsync();
        Assert.Equal(2, stored.SignCount);
    }

    [Fact]
    public async Task VerifyAssertion_RejectsReplayedOrRegressedCounter()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk", "Laptop");
        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 5));

        Assert.False(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 5));
        Assert.False(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 4));
    }

    [Fact]
    public async Task VerifyAssertion_AllowsZeroCounterAuthenticators()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk", "Laptop");

        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 0));
        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 0));
        Assert.Equal(0, (await db.WebAuthnCredentials.SingleAsync()).SignCount);
    }

    [Fact]
    public async Task VerifyAssertion_FailsForRevokedOrUnknownCredential()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk", "Laptop");
        Assert.True(await service.RevokePasskeyAsync(tenantId, userId, "cred-1"));
        Assert.False(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 1));

        Assert.False(await service.VerifyAssertionAsync(tenantId, userId, "cred-missing", 1));
        Assert.False(await service.RevokePasskeyAsync(tenantId, userId, "cred-missing"));
    }

    [Fact]
    public async Task RegisterPasskey_IsIdempotentAndScopedToUser()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var first = await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk-1", "Laptop");
        var second = await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk-2", "Phone");

        Assert.Equal(first.Id, second.Id);
        Assert.Equal("pk-2", second.PublicKeyBase64);
        Assert.Equal("Phone", second.DeviceName);
        Assert.Single(await db.WebAuthnCredentials.ToListAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterPasskeyAsync(tenantId, Guid.NewGuid(), "cred-1", "pk-3", "Other"));
    }

    [Fact]
    public async Task VerifyAssertion_IsTenantScoped()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantA, userId, "cred-1", "pk", "Laptop");

        Assert.True(await service.VerifyAssertionAsync(tenantA, userId, "cred-1", 1));
        Assert.False(await service.VerifyAssertionAsync(tenantB, userId, "cred-1", 2));
    }

    [Fact]
    public async Task RegisterPasskey_ReRegistrationClearsRevocation()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk", "Laptop");
        Assert.True(await service.RevokePasskeyAsync(tenantId, userId, "cred-1"));

        var renewed = await service.RegisterPasskeyAsync(tenantId, userId, "cred-1", "pk-new", "Laptop");
        Assert.Null(renewed.RevokedAt);
        Assert.True(await service.VerifyAssertionAsync(tenantId, userId, "cred-1", 1));
    }
}
