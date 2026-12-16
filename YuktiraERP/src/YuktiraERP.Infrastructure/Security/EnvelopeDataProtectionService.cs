using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Security;

/// <summary>
/// Local KEK provider backed by <see cref="IKeyProvider"/> using AES-256-GCM key wrapping.
/// </summary>
public sealed class LocalAesGcmKekProvider : IKekProvider
{
    private readonly IKeyProvider _keyProvider;

    public LocalAesGcmKekProvider(IKeyProvider keyProvider)
    {
        _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));
    }

    public string ProviderName => $"LocalKms:{_keyProvider.ProviderName}";
    public string CurrentKekId => _keyProvider.GetCurrentKeyId();

    public Task<WrappedDek> WrapDekAsync(byte[] plaintextDek, CancellationToken ct = default)
    {
        if (plaintextDek.Length != 32)
            throw new ArgumentException("DEK must be 256 bits (32 bytes).", nameof(plaintextDek));

        try
        {
            var kekId = _keyProvider.GetCurrentKeyId();
            var kek = _keyProvider.GetKey(kekId);
            var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
            var cipher = new byte[plaintextDek.Length];
            var tag = new byte[AesGcm.TagByteSizes.MaxSize];

            using var aes = new AesGcm(kek, AesGcm.TagByteSizes.MaxSize);
            aes.Encrypt(nonce, plaintextDek, cipher, tag);

            var wrapped = $"wdek:v1:{Convert.ToBase64String(nonce)}:{Convert.ToBase64String(tag)}:{Convert.ToBase64String(cipher)}";
            return Task.FromResult(new WrappedDek(kekId, wrapped));
        }
        catch (Exception ex) when (ex is not KmsUnavailableException)
        {
            throw new KmsUnavailableException($"Local KEK wrap failed for key '{CurrentKekId}'.", ex);
        }
    }

    public Task<byte[]> UnwrapDekAsync(string wrappedDekCiphertext, string kekId, CancellationToken ct = default)
    {
        try
        {
            var parts = wrappedDekCiphertext.Split(':');
            if (parts.Length != 5 || parts[0] != "wdek")
                throw new CryptographicException("Invalid wrapped DEK format.");

            var nonce = Convert.FromBase64String(parts[2]);
            var tag = Convert.FromBase64String(parts[3]);
            var cipher = Convert.FromBase64String(parts[4]);
            var plain = new byte[cipher.Length];

            var kek = _keyProvider.GetKey(kekId);
            using var aes = new AesGcm(kek, AesGcm.TagByteSizes.MaxSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Task.FromResult(plain);
        }
        catch (Exception ex) when (ex is not KmsUnavailableException)
        {
            throw new KmsUnavailableException($"Local KEK unwrap failed for key '{kekId}'.", ex);
        }
    }
}

/// <summary>
/// HashiCorp Vault Transit Engine KEK provider (/v1/{mount}/encrypt/{key} and /decrypt/{key}).
/// Fails closed with <see cref="KmsUnavailableException"/> on any transport, auth, or Vault error.
/// </summary>
public sealed class HashiCorpVaultTransitKekProvider : IKekProvider
{
    private readonly HttpClient _http;
    private readonly string _mountPath;
    private readonly string _keyName;
    private readonly string _token;

    public HashiCorpVaultTransitKekProvider(
        HttpClient httpClient,
        string vaultBaseUrl,
        string token,
        string keyName,
        string mountPath = "transit")
    {
        if (string.IsNullOrWhiteSpace(vaultBaseUrl))
            throw new ArgumentException("Vault base URL is required.", nameof(vaultBaseUrl));
        if (string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Vault token is required.", nameof(token));
        if (string.IsNullOrWhiteSpace(keyName))
            throw new ArgumentException("Vault transit key name is required.", nameof(keyName));

        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        if (_http.BaseAddress is null)
            _http.BaseAddress = new Uri(vaultBaseUrl.TrimEnd('/') + "/");
        _token = token;
        _keyName = keyName.Trim();
        _mountPath = mountPath.Trim('/');
    }

    public string ProviderName => "HashiCorpVaultTransit";
    public string CurrentKekId => $"vault:{_mountPath}/{_keyName}";

    public async Task<WrappedDek> WrapDekAsync(byte[] plaintextDek, CancellationToken ct = default)
    {
        if (plaintextDek.Length != 32)
            throw new ArgumentException("DEK must be 256 bits (32 bytes).", nameof(plaintextDek));

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"v1/{_mountPath}/encrypt/{_keyName}");
            req.Headers.Add("X-Vault-Token", _token);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Content = JsonContent.Create(new { plaintext = Convert.ToBase64String(plaintextDek) });

            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                throw new KmsUnavailableException($"Vault Transit encrypt failed with HTTP {(int)resp.StatusCode}.");

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var ciphertext = doc.RootElement.GetProperty("data").GetProperty("ciphertext").GetString();
            if (string.IsNullOrWhiteSpace(ciphertext))
                throw new KmsUnavailableException("Vault Transit returned an empty ciphertext.");

            return new WrappedDek(CurrentKekId, ciphertext);
        }
        catch (Exception ex) when (ex is not KmsUnavailableException)
        {
            throw new KmsUnavailableException("Vault Transit encrypt call failed.", ex);
        }
    }

    public async Task<byte[]> UnwrapDekAsync(string wrappedDekCiphertext, string kekId, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"v1/{_mountPath}/decrypt/{_keyName}");
            req.Headers.Add("X-Vault-Token", _token);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Content = JsonContent.Create(new { ciphertext = wrappedDekCiphertext });

            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                throw new KmsUnavailableException($"Vault Transit decrypt failed with HTTP {(int)resp.StatusCode}.");

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var plaintextB64 = doc.RootElement.GetProperty("data").GetProperty("plaintext").GetString();
            if (string.IsNullOrWhiteSpace(plaintextB64))
                throw new KmsUnavailableException("Vault Transit returned an empty plaintext.");

            return Convert.FromBase64String(plaintextB64);
        }
        catch (Exception ex) when (ex is not KmsUnavailableException)
        {
            throw new KmsUnavailableException("Vault Transit decrypt call failed.", ex);
        }
    }
}

/// <summary>
/// Per-tenant envelope encryption service using AES-256-GCM with tenant-bound AAD and KMS/Vault-wrapped DEKs.
/// </summary>
public sealed class EnvelopeDataProtectionService : IDataProtectionService
{
    private sealed class TenantDekRecord
    {
        public Guid TenantId { get; init; }
        public int Version { get; init; }
        public string KekId { get; set; } = string.Empty;
        public string WrappedKeyCiphertext { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; init; }
    }

    private readonly IKekProvider _kekProvider;
    private readonly ConcurrentDictionary<Guid, int> _activeDekVersion = new();
    private readonly ConcurrentDictionary<(Guid TenantId, int Version), TenantDekRecord> _deks = new();
    private readonly SemaphoreSlim _dekGate = new(1, 1);

    public EnvelopeDataProtectionService(IKekProvider kekProvider)
    {
        _kekProvider = kekProvider ?? throw new ArgumentNullException(nameof(kekProvider));
    }

    public async Task<EnvelopeCiphertext> EncryptAsync(Guid tenantId, string plaintext, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId must be non-empty.", nameof(tenantId));
        if (plaintext is null)
            throw new ArgumentNullException(nameof(plaintext));

        var dekRecord = await GetOrCreateActiveDekAsync(tenantId, ct);
        var dekBytes = await _kekProvider.UnwrapDekAsync(dekRecord.WrappedKeyCiphertext, dekRecord.KekId, ct);
        try
        {
            return EncryptWithDek(tenantId, dekRecord.KekId, dekRecord.Version, dekBytes, plaintext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dekBytes);
        }
    }

    public async Task<string> DecryptAsync(Guid tenantId, EnvelopeCiphertext envelope, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId must be non-empty.", nameof(tenantId));
        ArgumentNullException.ThrowIfNull(envelope);

        if (!_deks.TryGetValue((tenantId, envelope.DekVersion), out var dekRecord))
            throw new CryptographicException($"No DEK version {envelope.DekVersion} found for tenant '{tenantId}'.");

        var dekBytes = await _kekProvider.UnwrapDekAsync(dekRecord.WrappedKeyCiphertext, dekRecord.KekId, ct);
        try
        {
            var nonce = Convert.FromBase64String(envelope.Nonce);
            var tag = Convert.FromBase64String(envelope.Tag);
            var cipher = Convert.FromBase64String(envelope.Ciphertext);
            var plain = new byte[cipher.Length];
            var aad = BuildAad(tenantId, envelope.DekVersion);

            using var aes = new AesGcm(dekBytes, AesGcm.TagByteSizes.MaxSize);
            aes.Decrypt(nonce, cipher, tag, plain, aad);
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dekBytes);
        }
    }

    public async Task<int> RewrapTenantDeksAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId must be non-empty.", nameof(tenantId));

        await _dekGate.WaitAsync(ct);
        try
        {
            var tenantRecords = _deks.Values.Where(d => d.TenantId == tenantId).ToList();
            var rewrapped = 0;
            foreach (var rec in tenantRecords)
            {
                var dek = await _kekProvider.UnwrapDekAsync(rec.WrappedKeyCiphertext, rec.KekId, ct);
                try
                {
                    var wrapped = await _kekProvider.WrapDekAsync(dek, ct);
                    rec.KekId = wrapped.KekId;
                    rec.WrappedKeyCiphertext = wrapped.WrappedKeyCiphertext;
                    rewrapped++;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(dek);
                }
            }

            return rewrapped;
        }
        finally
        {
            _dekGate.Release();
        }
    }

    public async Task<KeyRotationCheckpoint> RotateTenantDekAsync(
        Guid tenantId,
        IReadOnlyList<(string Id, EnvelopeCiphertext Ciphertext)> items,
        Func<string, EnvelopeCiphertext, CancellationToken, Task> onReEncrypted,
        string? resumeAfterCursor = null,
        int batchSize = 100,
        CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId must be non-empty.", nameof(tenantId));
        if (batchSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(batchSize), "Batch size must be positive.");

        var targetDek = await CreateNextDekVersionAsync(tenantId, ct);
        var ordered = items.OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        var toProcess = string.IsNullOrWhiteSpace(resumeAfterCursor)
            ? ordered
            : ordered.Where(i => string.CompareOrdinal(i.Id, resumeAfterCursor) > 0).ToList();

        var slice = toProcess.Take(batchSize).ToList();
        var processed = 0;
        string? lastCursor = resumeAfterCursor;

        foreach (var (id, current) in slice)
        {
            ct.ThrowIfCancellationRequested();
            var plaintext = await DecryptAsync(tenantId, current, ct);
            var dekBytes = await _kekProvider.UnwrapDekAsync(targetDek.WrappedKeyCiphertext, targetDek.KekId, ct);
            EnvelopeCiphertext reEncrypted;
            try
            {
                reEncrypted = EncryptWithDek(tenantId, targetDek.KekId, targetDek.Version, dekBytes, plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(dekBytes);
            }

            await onReEncrypted(id, reEncrypted, ct);
            processed++;
            lastCursor = id;
        }

        var completed = toProcess.Count <= slice.Count;
        return new KeyRotationCheckpoint(
            tenantId,
            targetDek.KekId,
            targetDek.Version,
            processed,
            ordered.Count,
            lastCursor,
            completed,
            DateTime.UtcNow);
    }

    private async Task<TenantDekRecord> GetOrCreateActiveDekAsync(Guid tenantId, CancellationToken ct)
    {
        if (_activeDekVersion.TryGetValue(tenantId, out var version) &&
            _deks.TryGetValue((tenantId, version), out var existing))
        {
            return existing;
        }

        await _dekGate.WaitAsync(ct);
        try
        {
            if (_activeDekVersion.TryGetValue(tenantId, out version) &&
                _deks.TryGetValue((tenantId, version), out existing))
            {
                return existing;
            }

            return await MintDekLockedAsync(tenantId, 1, ct);
        }
        finally
        {
            _dekGate.Release();
        }
    }

    private async Task<TenantDekRecord> CreateNextDekVersionAsync(Guid tenantId, CancellationToken ct)
    {
        await _dekGate.WaitAsync(ct);
        try
        {
            var nextVersion = _activeDekVersion.TryGetValue(tenantId, out var current) ? current + 1 : 1;
            return await MintDekLockedAsync(tenantId, nextVersion, ct);
        }
        finally
        {
            _dekGate.Release();
        }
    }

    private async Task<TenantDekRecord> MintDekLockedAsync(Guid tenantId, int version, CancellationToken ct)
    {
        var dek = RandomNumberGenerator.GetBytes(32);
        try
        {
            var wrapped = await _kekProvider.WrapDekAsync(dek, ct);
            var rec = new TenantDekRecord
            {
                TenantId = tenantId,
                Version = version,
                KekId = wrapped.KekId,
                WrappedKeyCiphertext = wrapped.WrappedKeyCiphertext,
                CreatedAtUtc = DateTime.UtcNow
            };
            _deks[(tenantId, version)] = rec;
            _activeDekVersion[tenantId] = version;
            return rec;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dek);
        }
    }

    private static EnvelopeCiphertext EncryptWithDek(
        Guid tenantId,
        string kekId,
        int dekVersion,
        byte[] dekBytes,
        string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var aad = BuildAad(tenantId, dekVersion);

        using var aes = new AesGcm(dekBytes, AesGcm.TagByteSizes.MaxSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag, aad);

        return new EnvelopeCiphertext(
            Convert.ToBase64String(cipherBytes),
            kekId,
            Convert.ToBase64String(nonce),
            Convert.ToBase64String(tag),
            dekVersion);
    }

    private static byte[] BuildAad(Guid tenantId, int dekVersion) =>
        Encoding.UTF8.GetBytes($"tenant:{tenantId:N}|dek:{dekVersion}");
}
