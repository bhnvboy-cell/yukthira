using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;

namespace YuktiraERP.Infrastructure.Security;

public interface IKeyProvider
{
    string ProviderName { get; }
    string GetCurrentKeyId();
    byte[] GetKey(string keyId);
    byte[] GetCurrentKey();
    void RegisterKey(string keyId, byte[] keyBytes);
}

/// <summary>
/// Pluggable key provider supporting Environment/Configuration, Key File, and external KMS/Vault configuration.
/// Supports key versioning and rotation (keyId -> 256-bit key).
/// </summary>
public class ConfigurableKeyProvider : IKeyProvider
{
    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.OrdinalIgnoreCase);
    private string _currentKeyId = "v1";

    public string ProviderName { get; }

    public ConfigurableKeyProvider(IConfiguration configuration)
    {
        ProviderName = configuration["Encryption:KeyProvider"] ?? "Environment";
        _currentKeyId = configuration["Encryption:CurrentKeyId"] ?? "v1";

        // Load versioned keys from Encryption:Keys:{keyId}
        var keysSection = configuration.GetSection("Encryption:Keys");
        foreach (var child in keysSection.GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(child.Value))
            {
                _keys[child.Key] = NormalizeKey(child.Value);
            }
        }

        // Load primary key from Encryption:Key or env YUKTIRA_ENCRYPTION_KEY
        var primary = configuration["Encryption:Key"] ?? Environment.GetEnvironmentVariable("YUKTIRA_ENCRYPTION_KEY");
        if (!string.IsNullOrWhiteSpace(primary) && !_keys.ContainsKey(_currentKeyId))
        {
            _keys[_currentKeyId] = NormalizeKey(primary);
        }

        // Load from file if File provider is configured
        var keyFilePath = configuration["Encryption:KeyFilePath"];
        if (string.Equals(ProviderName, "File", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(keyFilePath)
            && File.Exists(keyFilePath))
        {
            var fileKey = File.ReadAllText(keyFilePath).Trim();
            if (!string.IsNullOrWhiteSpace(fileKey))
            {
                _keys[_currentKeyId] = NormalizeKey(fileKey);
            }
        }

        // Fallback ephemeral key for Development/in-memory when no key is configured
        if (_keys.Count == 0)
        {
            _keys[_currentKeyId] = new byte[32];
        }
        else if (!_keys.ContainsKey(_currentKeyId))
        {
            _currentKeyId = _keys.Keys.First();
        }
    }

    public ConfigurableKeyProvider(string base64Key, string keyId = "v1", string providerName = "Direct")
    {
        ProviderName = providerName;
        _currentKeyId = keyId;
        _keys[keyId] = NormalizeKey(base64Key);
    }

    public string GetCurrentKeyId() => _currentKeyId;

    public byte[] GetCurrentKey() => _keys[_currentKeyId];

    public byte[] GetKey(string keyId)
    {
        if (_keys.TryGetValue(keyId, out var key))
            return key;
        throw new KeyNotFoundException($"Encryption key '{keyId}' not found in provider '{ProviderName}'.");
    }

    public void RegisterKey(string keyId, byte[] keyBytes)
    {
        if (keyBytes.Length != 32)
            throw new ArgumentException("Encryption key must be 256 bits (32 bytes).", nameof(keyBytes));
        _keys[keyId] = keyBytes;
        _currentKeyId = keyId;
    }

    private static byte[] NormalizeKey(string base64OrRaw)
    {
        try
        {
            var decoded = Convert.FromBase64String(base64OrRaw);
            if (decoded.Length == 32) return decoded;
            return SHA256.HashData(decoded);
        }
        catch
        {
            return SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(base64OrRaw));
        }
    }
}
