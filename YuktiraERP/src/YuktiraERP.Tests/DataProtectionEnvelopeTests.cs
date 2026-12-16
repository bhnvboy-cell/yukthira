using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Tests;

public class DataProtectionEnvelopeTests
{
    private static ConfigurableKeyProvider CreateKeyProvider()
    {
        var key1 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return new ConfigurableKeyProvider(key1, "kek-v1", "TestKms");
    }

    [Fact]
    public async Task EncryptDecrypt_RoundTripsWithUniqueNoncesAndTenantIsolation()
    {
        var sut = new EnvelopeDataProtectionService(new LocalAesGcmKekProvider(CreateKeyProvider()));
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var env1 = await sut.EncryptAsync(tenantA, "SA0380000000608010167519");
        var env2 = await sut.EncryptAsync(tenantA, "SA0380000000608010167519");

        Assert.NotEqual(env1.Nonce, env2.Nonce);
        Assert.NotEqual(env1.Ciphertext, env2.Ciphertext);
        Assert.Equal("kek-v1", env1.KeyId);
        Assert.Equal(1, env1.DekVersion);

        Assert.Equal("SA0380000000608010167519", await sut.DecryptAsync(tenantA, env1));
        await Assert.ThrowsAsync<CryptographicException>(() => sut.DecryptAsync(tenantB, env1));
    }

    [Fact]
    public async Task Decrypt_RejectsTamperedTagOrCiphertext()
    {
        var sut = new EnvelopeDataProtectionService(new LocalAesGcmKekProvider(CreateKeyProvider()));
        var tenant = Guid.NewGuid();
        var env = await sut.EncryptAsync(tenant, "sensitive-iban");

        var badTag = Convert.FromBase64String(env.Tag);
        badTag[0] ^= 0xFF;
        var tampered = env with { Tag = Convert.ToBase64String(badTag) };

        await Assert.ThrowsAnyAsync<CryptographicException>(() => sut.DecryptAsync(tenant, tampered));
    }

    [Fact]
    public async Task RewrapTenantDeks_RewrapsUnderNewKekWithoutChangingPayload()
    {
        var keys = CreateKeyProvider();
        var sut = new EnvelopeDataProtectionService(new LocalAesGcmKekProvider(keys));
        var tenant = Guid.NewGuid();

        var env = await sut.EncryptAsync(tenant, "payroll-secret");
        keys.RegisterKey("kek-v2", RandomNumberGenerator.GetBytes(32));

        var count = await sut.RewrapTenantDeksAsync(tenant);
        Assert.Equal(1, count);
        Assert.Equal("payroll-secret", await sut.DecryptAsync(tenant, env));
    }

    [Fact]
    public async Task RotateTenantDek_SupportsBoundedBatchesAndCheckpointedResume()
    {
        var sut = new EnvelopeDataProtectionService(new LocalAesGcmKekProvider(CreateKeyProvider()));
        var tenant = Guid.NewGuid();

        var store = new Dictionary<string, EnvelopeCiphertext>();
        for (var i = 1; i <= 5; i++)
            store[$"rec-{i:D2}"] = await sut.EncryptAsync(tenant, $"secret-{i}");

        var firstBatch = await sut.RotateTenantDekAsync(
            tenant,
            store.Select(kv => (kv.Key, kv.Value)).ToList(),
            (id, reEnc, _) => { store[id] = reEnc; return Task.CompletedTask; },
            resumeAfterCursor: null,
            batchSize: 2);

        Assert.False(firstBatch.Completed);
        Assert.Equal(2, firstBatch.ProcessedCount);
        Assert.Equal("rec-02", firstBatch.LastCursor);
        Assert.Equal(2, firstBatch.TargetDekVersion);

        var secondBatch = await sut.RotateTenantDekAsync(
            tenant,
            store.Select(kv => (kv.Key, kv.Value)).ToList(),
            (id, reEnc, _) => { store[id] = reEnc; return Task.CompletedTask; },
            resumeAfterCursor: firstBatch.LastCursor,
            batchSize: 10);

        Assert.True(secondBatch.Completed);
        Assert.Equal(3, secondBatch.ProcessedCount);
        Assert.Equal("rec-05", secondBatch.LastCursor);

        for (var i = 1; i <= 5; i++)
        {
            var plain = await sut.DecryptAsync(tenant, store[$"rec-{i:D2}"]);
            Assert.Equal($"secret-{i}", plain);
        }
    }

    [Fact]
    public async Task VaultTransitKekProvider_WrapsUnwrapsAndFailsClosedWhenUnavailable()
    {
        var handler = new FakeVaultHandler();
        using var http = new HttpClient(handler);
        var vault = new HashiCorpVaultTransitKekProvider(http, "https://vault.internal:8200", "s.testtoken", "yuktira-kek");
        var sut = new EnvelopeDataProtectionService(vault);
        var tenant = Guid.NewGuid();

        var env = await sut.EncryptAsync(tenant, "vault-protected-value");
        Assert.Equal("vault:transit/yuktira-kek", env.KeyId);
        Assert.Equal("vault-protected-value", await sut.DecryptAsync(tenant, env));

        handler.ForceUnavailable = true;
        await Assert.ThrowsAsync<KmsUnavailableException>(() => sut.EncryptAsync(tenant, "must-fail-closed"));
        await Assert.ThrowsAsync<KmsUnavailableException>(() => sut.DecryptAsync(tenant, env));
    }

    private sealed class FakeVaultHandler : HttpMessageHandler
    {
        public bool ForceUnavailable { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (ForceUnavailable)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (request.RequestUri!.AbsolutePath.Contains("/encrypt/", StringComparison.Ordinal))
            {
                var pt = doc.RootElement.GetProperty("plaintext").GetString()!;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { data = new { ciphertext = $"vault:v1:{pt}" } }), Encoding.UTF8, "application/json")
                };
            }

            if (request.RequestUri!.AbsolutePath.Contains("/decrypt/", StringComparison.Ordinal))
            {
                var ct = doc.RootElement.GetProperty("ciphertext").GetString()!;
                var pt = ct.Replace("vault:v1:", "", StringComparison.Ordinal);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { data = new { plaintext = pt } }), Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
