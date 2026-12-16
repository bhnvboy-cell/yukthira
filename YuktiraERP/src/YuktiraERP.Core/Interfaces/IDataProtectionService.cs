namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Envelope-encrypted payload carrying ciphertext, KEK/DEK metadata, AES-GCM nonce, and authentication tag.
/// </summary>
public sealed record EnvelopeCiphertext(
    string Ciphertext,
    string KeyId,
    string Nonce,
    string Tag,
    int DekVersion);

/// <summary>
/// Wrapped per-tenant Data Encryption Key produced by a KMS/Vault Key Encryption Key (KEK).
/// </summary>
public sealed record WrappedDek(
    string KekId,
    string WrappedKeyCiphertext);

/// <summary>
/// Resumable checkpoint for bounded-batch DEK rotation and re-encryption.
/// </summary>
public sealed record KeyRotationCheckpoint(
    Guid TenantId,
    string TargetKeyId,
    int TargetDekVersion,
    int ProcessedCount,
    int TotalCount,
    string? LastCursor,
    bool Completed,
    DateTime UpdatedAtUtc);

/// <summary>
/// Raised when a KMS/Vault KEK provider is unavailable or rejects a wrap/unwrap operation.
/// Callers must fail closed and never fall back to plaintext storage.
/// </summary>
public sealed class KmsUnavailableException : Exception
{
    public KmsUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Key Encryption Key (KEK) provider abstraction implemented by local KMS, HashiCorp Vault Transit, or cloud HSM.
/// </summary>
public interface IKekProvider
{
    string ProviderName { get; }
    string CurrentKekId { get; }
    Task<WrappedDek> WrapDekAsync(byte[] plaintextDek, CancellationToken ct = default);
    Task<byte[]> UnwrapDekAsync(string wrappedDekCiphertext, string kekId, CancellationToken ct = default);
}

/// <summary>
/// Envelope encryption service using KMS/Vault-wrapped per-tenant DEKs, AES-256-GCM with tenant-bound AAD,
/// KEK rewrapping, and checkpointed bounded-batch rotation.
/// </summary>
public interface IDataProtectionService
{
    Task<EnvelopeCiphertext> EncryptAsync(Guid tenantId, string plaintext, CancellationToken ct = default);
    Task<string> DecryptAsync(Guid tenantId, EnvelopeCiphertext envelope, CancellationToken ct = default);
    Task<int> RewrapTenantDeksAsync(Guid tenantId, CancellationToken ct = default);
    Task<KeyRotationCheckpoint> RotateTenantDekAsync(
        Guid tenantId,
        IReadOnlyList<(string Id, EnvelopeCiphertext Ciphertext)> items,
        Func<string, EnvelopeCiphertext, CancellationToken, Task> onReEncrypted,
        string? resumeAfterCursor = null,
        int batchSize = 100,
        CancellationToken ct = default);
}
