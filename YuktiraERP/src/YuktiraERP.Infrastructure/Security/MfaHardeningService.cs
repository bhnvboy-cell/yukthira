using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Security;

public interface IMfaHardeningService
{
    Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(Guid tenantId, Guid userId, int count = 8, CancellationToken ct = default);
    Task<bool> VerifyAndConsumeRecoveryCodeAsync(Guid tenantId, Guid userId, string code, CancellationToken ct = default);
    Task<bool> IsMfaEnforcedAsync(Guid tenantId, string role, CancellationToken ct = default);
    Task<WebAuthnCredentialEntity> RegisterPasskeyAsync(Guid tenantId, Guid userId, string credentialId, string publicKeyBase64, string deviceName, CancellationToken ct = default);
    Task<bool> StoreChallengeAsync(Guid tenantId, Guid userId, string credentialId, string challenge, TimeSpan? ttl = null, CancellationToken ct = default);
    Task<bool> VerifySignedAssertionAsync(Guid tenantId, Guid userId, WebAuthnSignedAssertion assertion, CancellationToken ct = default);
    Task<bool> VerifyAssertionAsync(Guid tenantId, Guid userId, string credentialId, long newSignCount, CancellationToken ct = default);
    Task<bool> RevokePasskeyAsync(Guid tenantId, Guid userId, string credentialId, CancellationToken ct = default);
    string IssueStepUpToken(Guid tenantId, Guid userId, string action, TimeSpan? ttl = null);
    bool ValidateStepUpToken(string token, Guid tenantId, Guid userId, string action);
}

public class MfaHardeningService : IMfaHardeningService
{
    private readonly YuktiraDbContext _db;
    private readonly byte[] _signingKey;

    public MfaHardeningService(YuktiraDbContext db, IConfiguration configuration)
    {
        _db = db;
        var secret = configuration["Jwt:Secret"] ?? configuration["Encryption:Key"] ?? "dev-only-stepup-key-change-in-prod";
        _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    }

    public async Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(Guid tenantId, Guid userId, int count = 8, CancellationToken ct = default)
    {
        var existing = await _db.MfaRecoveryCodes
            .IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId && x.UserId == userId && !x.IsUsed)
            .ToListAsync(ct);

        if (existing.Count > 0)
            _db.MfaRecoveryCodes.RemoveRange(existing);

        var codes = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToUpperInvariant();
            var formatted = $"{raw[..5]}-{raw[5..]}";
            codes.Add(formatted);
            _db.MfaRecoveryCodes.Add(new MfaRecoveryCodeEntity
            {
                TenantId = tenantId,
                UserId = userId,
                CodeHash = HashCode(formatted),
                IsUsed = false
            });
        }

        await _db.SaveChangesAsync(ct);
        return codes;
    }

    public async Task<bool> VerifyAndConsumeRecoveryCodeAsync(Guid tenantId, Guid userId, string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var hash = HashCode(code.Trim().ToUpperInvariant());

        var match = await _db.MfaRecoveryCodes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.UserId == userId && !x.IsUsed && x.CodeHash == hash, ct);

        if (match == null) return false;
        match.IsUsed = true;
        match.UsedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> IsMfaEnforcedAsync(Guid tenantId, string role, CancellationToken ct = default)
    {
        var policies = await _db.TenantIdentityProviders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.IsEnabled && x.EnforceMfa)
            .ToListAsync(ct);

        foreach (var p in policies)
        {
            var roles = p.EnforcedRolesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (roles.Length == 0 || roles.Contains(role, StringComparer.OrdinalIgnoreCase) || roles.Contains("*"))
                return true;
        }
        return false;
    }

    public async Task<WebAuthnCredentialEntity> RegisterPasskeyAsync(
        Guid tenantId, Guid userId, string credentialId, string publicKeyBase64, string deviceName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(credentialId))
            throw new ArgumentException("CredentialId is required.", nameof(credentialId));

        var existing = await _db.WebAuthnCredentials
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.CredentialId == credentialId,
                ct);

        if (existing != null)
        {
            if (existing.UserId != userId)
                throw new InvalidOperationException("Credential is already registered to another user.");

            // Re-registration refreshes the stored key and clears a prior revocation.
            existing.PublicKeyBase64 = publicKeyBase64;
            existing.DeviceName = string.IsNullOrWhiteSpace(deviceName) ? existing.DeviceName : deviceName;
            existing.RevokedAt = null;
            existing.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return existing;
        }

        var entity = new WebAuthnCredentialEntity
        {
            TenantId = tenantId,
            UserId = userId,
            CredentialId = credentialId,
            PublicKeyBase64 = publicKeyBase64,
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Passkey" : deviceName,
            SignCount = 0
        };
        _db.WebAuthnCredentials.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<bool> VerifyAssertionAsync(
        Guid tenantId, Guid userId, string credentialId, long newSignCount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(credentialId)) return false;

        var credential = await _db.WebAuthnCredentials
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.UserId == userId && x.CredentialId == credentialId,
                ct);

        if (credential == null || credential.RevokedAt != null) return false;

        // WebAuthn signature counters are optional: authenticators that do not implement
        // them always report 0. When both sides report a counter, it must strictly increase;
        // a repeat or regression indicates a possible cloned authenticator, so fail closed.
        if (credential.SignCount != 0 && newSignCount != 0 && newSignCount <= credential.SignCount)
            return false;

        if (newSignCount != 0)
        {
            credential.SignCount = newSignCount;
            credential.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        return true;
    }

    public async Task<bool> RevokePasskeyAsync(
        Guid tenantId, Guid userId, string credentialId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(credentialId)) return false;

        var credential = await _db.WebAuthnCredentials
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.UserId == userId && x.CredentialId == credentialId,
                ct);

        if (credential == null) return false;
        if (credential.RevokedAt == null)
        {
            credential.RevokedAt = DateTime.UtcNow;
            credential.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
        return true;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Challenge, DateTime ExpiresAtUtc)> _webAuthnChallenges = new();

    public Task<bool> StoreChallengeAsync(
        Guid tenantId, Guid userId, string credentialId, string challenge, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(credentialId) || string.IsNullOrWhiteSpace(challenge))
            return Task.FromResult(false);

        var key = $"{tenantId:N}:{userId:N}:{credentialId}";
        _webAuthnChallenges[key] = (challenge, DateTime.UtcNow.Add(ttl ?? TimeSpan.FromMinutes(5)));
        return Task.FromResult(true);
    }

    public async Task<bool> VerifySignedAssertionAsync(
        Guid tenantId, Guid userId, WebAuthnSignedAssertion assertion, CancellationToken ct = default)
    {
        if (assertion == null || string.IsNullOrWhiteSpace(assertion.CredentialId))
            return false;

        var key = $"{tenantId:N}:{userId:N}:{assertion.CredentialId}";
        if (!_webAuthnChallenges.TryRemove(key, out var entry) || entry.ExpiresAtUtc < DateTime.UtcNow)
            return false;

        var credential = await _db.WebAuthnCredentials
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.UserId == userId && x.CredentialId == assertion.CredentialId && x.RevokedAt == null,
                ct);

        if (credential == null || assertion.SignCount <= credential.SignCount)
            return false;

        byte[] publicKey;
        try { publicKey = Convert.FromBase64String(credential.PublicKeyBase64); }
        catch (FormatException) { return false; }

        if (!WebAuthnAssertionVerifier.Verify(publicKey, assertion, entry.Challenge))
            return false;

        credential.SignCount = assertion.SignCount;
        credential.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public string IssueStepUpToken(Guid tenantId, Guid userId, string action, TimeSpan? ttl = null)
    {
        var exp = DateTimeOffset.UtcNow.Add(ttl ?? TimeSpan.FromMinutes(5)).ToUnixTimeSeconds();
        var payload = $"{tenantId:N}|{userId:N}|{action}|{exp}";
        var payloadB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));
        var sig = ComputeHmac(payloadB64);
        return $"{payloadB64}.{sig}";
    }

    public bool ValidateStepUpToken(string token, Guid tenantId, Guid userId, string action)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        var parts = token.Split('.');
        if (parts.Length != 2) return false;

        var expectedSig = ComputeHmac(parts[0]);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[1]), Encoding.UTF8.GetBytes(expectedSig)))
            return false;

        var payload = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]));
        var fields = payload.Split('|');
        if (fields.Length != 4) return false;
        if (!Guid.TryParseExact(fields[0], "N", out var tId) || tId != tenantId) return false;
        if (!Guid.TryParseExact(fields[1], "N", out var uId) || uId != userId) return false;
        if (!string.Equals(fields[2], action, StringComparison.OrdinalIgnoreCase)) return false;
        if (!long.TryParse(fields[3], out var exp)) return false;

        return DateTimeOffset.UtcNow.ToUnixTimeSeconds() <= exp;
    }

    private string ComputeHmac(string data)
    {
        using var hmac = new HMACSHA256(_signingKey);
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }

    private static string HashCode(string code)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
    }
}
