using System.Security.Cryptography;
using System.Text;

namespace YuktiraERP.Infrastructure.Security;

/// <summary>
/// Authenticated AES-256-GCM encryption service with key versioning and rotation support.
/// Backward-compatible decryption for legacy AES-CBC payloads.
/// </summary>
public class AesEncryptionService : IEncryptionService
{
    private readonly IKeyProvider _keyProvider;

    public AesEncryptionService(string base64Key)
        : this(new ConfigurableKeyProvider(ValidateBase64Key256(base64Key)))
    {
    }

    private static string ValidateBase64Key256(string base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
            throw new ArgumentException("Encryption key cannot be null or empty.", nameof(base64Key));
        var decoded = Convert.FromBase64String(base64Key);
        if (decoded.Length != 32)
            throw new ArgumentException("Encryption key must be 256 bits (32 bytes).", nameof(base64Key));
        return base64Key;
    }

    public AesEncryptionService(IKeyProvider keyProvider)
    {
        _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));
    }

    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;

        var keyId = _keyProvider.GetCurrentKeyId();
        var key = _keyProvider.GetKey(keyId);

        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize); // 12 bytes
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize]; // 16 bytes

        using var aesGcm = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
        aesGcm.Encrypt(nonce, plainBytes, cipherBytes, tag);

        return $"gcm:{keyId}:{Convert.ToBase64String(nonce)}:{Convert.ToBase64String(tag)}:{Convert.ToBase64String(cipherBytes)}";
    }

    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return string.Empty;

        if (cipherText.StartsWith("gcm:", StringComparison.Ordinal))
        {
            var parts = cipherText.Split(':');
            if (parts.Length != 5)
                throw new CryptographicException("Invalid AES-GCM payload format.");

            var keyId = parts[1];
            var nonce = Convert.FromBase64String(parts[2]);
            var tag = Convert.FromBase64String(parts[3]);
            var cipherBytes = Convert.FromBase64String(parts[4]);
            var plainBytes = new byte[cipherBytes.Length];

            var key = _keyProvider.GetKey(keyId);
            using var aesGcm = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
            aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
            return Encoding.UTF8.GetString(plainBytes);
        }

        // Legacy AES-CBC fallback for existing encrypted columns prior to Phase 3
        return DecryptLegacyCbc(cipherText, _keyProvider.GetCurrentKey());
    }

    public string RotateReEncrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return string.Empty;
        var plain = Decrypt(cipherText);
        return Encrypt(plain);
    }

    private static string DecryptLegacyCbc(string cipherText, byte[] key)
    {
        var fullBytes = Convert.FromBase64String(cipherText);
        using var aes = Aes.Create();
        aes.Key = key;
        var ivLen = aes.BlockSize / 8;
        if (fullBytes.Length <= ivLen)
            throw new CryptographicException("Invalid legacy AES-CBC payload.");

        var iv = new byte[ivLen];
        var cipher = new byte[fullBytes.Length - ivLen];
        Buffer.BlockCopy(fullBytes, 0, iv, 0, ivLen);
        Buffer.BlockCopy(fullBytes, ivLen, cipher, 0, cipher.Length);
        aes.IV = iv;

        using var decryptor = aes.CreateDecryptor();
        var plainBytes = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
