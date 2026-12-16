using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace YuktiraERP.Infrastructure.Security;

public sealed record WebAuthnSignedAssertion(
    string CredentialId,
    long SignCount,
    string AuthenticatorData,
    string ClientDataJson,
    string Signature,
    string ExpectedOrigin,
    string RpId);

/// <summary>
/// Server-side WebAuthn assertion verification. Validates the client-data type/challenge/origin,
/// the RP-ID hash and user-presence flag in the authenticator data, and the ECDSA (ES256) or
/// RSA (RS256) signature over authenticatorData || SHA256(clientDataJSON) using the stored
/// COSE public key. The caller supplies the expected single-use challenge from server state.
/// </summary>
public static class WebAuthnAssertionVerifier
{
    public static bool Verify(byte[] cosePublicKey, WebAuthnSignedAssertion assertion, string expectedChallenge)
    {
        if (cosePublicKey.Length == 0 || string.IsNullOrWhiteSpace(expectedChallenge)) return false;

        byte[] clientDataBytes, authData, signature;
        try
        {
            clientDataBytes = Decode(assertion.ClientDataJson);
            authData = Decode(assertion.AuthenticatorData);
            signature = Decode(assertion.Signature);
        }
        catch (FormatException)
        {
            return false;
        }

        if (!VerifyClientData(clientDataBytes, expectedChallenge, assertion.ExpectedOrigin))
            return false;

        if (!VerifyAuthenticatorData(authData, assertion.RpId))
            return false;

        var clientDataHash = SHA256.HashData(clientDataBytes);
        var signed = new byte[authData.Length + clientDataHash.Length];
        Buffer.BlockCopy(authData, 0, signed, 0, authData.Length);
        Buffer.BlockCopy(clientDataHash, 0, signed, authData.Length, clientDataHash.Length);

        try
        {
            var cose = ParseCoseKey(cosePublicKey);
            return cose.Kty switch
            {
                2 => VerifyEc2(cose, signed, signature),
                3 => VerifyRsa(cose, signed, signature),
                _ => false
            };
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool VerifyClientData(byte[] clientData, string expectedChallenge, string expectedOrigin)
    {
        try
        {
            using var doc = JsonDocument.Parse(clientData);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "webauthn.get")
                return false;
            if (!root.TryGetProperty("challenge", out var challenge) ||
                !string.Equals(challenge.GetString(), expectedChallenge, StringComparison.Ordinal))
                return false;
            if (!root.TryGetProperty("origin", out var origin) ||
                !OriginMatches(origin.GetString(), expectedOrigin))
                return false;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool OriginMatches(string? actual, string expected)
    {
        if (string.IsNullOrWhiteSpace(actual) || string.IsNullOrWhiteSpace(expected)) return false;
        if (string.Equals(actual.TrimEnd('/'), expected.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            return true;

        // Compare scheme+host+port when the caller passes just an origin or a full URL.
        if (Uri.TryCreate(actual, UriKind.Absolute, out var a) && Uri.TryCreate(expected, UriKind.Absolute, out var e))
            return string.Equals(a.GetLeftPart(UriPartial.Authority), e.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase);

        return false;
    }

    private static bool VerifyAuthenticatorData(byte[] authData, string rpId)
    {
        if (authData.Length < 37) return false;

        var expectedRpIdHash = SHA256.HashData(Encoding.UTF8.GetBytes(rpId));
        if (!CryptographicOperations.FixedTimeEquals(
                authData.AsSpan(0, 32), expectedRpIdHash))
            return false;

        var flags = authData[32];
        const byte userPresent = 0x01;
        return (flags & userPresent) != 0;
    }

    private static bool VerifyEc2(CoseKey cose, byte[] signed, byte[] signature)
    {
        if (cose.X == null || cose.Y == null) return false;

        using var ecdsa = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = cose.X, Y = cose.Y }
        });
        return ecdsa.VerifyData(signed, signature, HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence);
    }

    private static bool VerifyRsa(CoseKey cose, byte[] signed, byte[] signature)
    {
        if (cose.N == null || cose.E == null) return false;

        using var rsa = RSA.Create(new RSAParameters { Modulus = cose.N, Exponent = cose.E });
        return rsa.VerifyData(signed, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private sealed class CoseKey
    {
        public int Kty { get; init; }
        public byte[]? X { get; init; }
        public byte[]? Y { get; init; }
        public byte[]? N { get; init; }
        public byte[]? E { get; init; }
    }

    private static CoseKey ParseCoseKey(byte[] cbor)
    {
        var map = ParseCborMap(cbor);
        return new CoseKey
        {
            Kty = (int)GetInt(map, 1),
            X = GetBytes(map, -2),
            Y = GetBytes(map, -3),
            N = GetBytes(map, -1),
            E = GetBytes(map, -2)
        };
    }

    private static Dictionary<long, object> ParseCborMap(byte[] data)
    {
        var position = 0;
        var (major, count) = ReadHeader(data, ref position);
        if (major != 5) throw new FormatException("COSE key must be a CBOR map.");

        var map = new Dictionary<long, object>((int)count);
        for (ulong i = 0; i < count; i++)
        {
            var (keyMajor, key) = ReadHeader(data, ref position);
            if (keyMajor != 0 && keyMajor != 1) throw new FormatException("COSE key map keys must be integers.");
            var normalizedKey = keyMajor == 1 ? -1L - (long)key : (long)key;

            var value = ReadValue(data, ref position);
            map[normalizedKey] = value;
        }

        if (position != data.Length) throw new FormatException("Trailing bytes in COSE key.");
        return map;
    }

    private static object ReadValue(byte[] data, ref int position)
    {
        var (major, value) = ReadHeader(data, ref position);
        switch (major)
        {
            case 0:
                return (long)value;
            case 1:
                return -1 - (long)value;
            case 2:
            {
                var bytes = new byte[value];
                Buffer.BlockCopy(data, position, bytes, 0, (int)value);
                position += (int)value;
                return bytes;
            }
            case 3:
            {
                var text = Encoding.UTF8.GetString(data, position, (int)value);
                position += (int)value;
                return text;
            }
            default:
                throw new FormatException($"Unsupported CBOR major type {major} in COSE key.");
        }
    }

    private static (int Major, ulong Value) ReadHeader(byte[] data, ref int position)
    {
        if (position >= data.Length) throw new FormatException("Truncated CBOR value.");
        var initial = data[position++];
        var major = initial >> 5;
        var additional = initial & 0x1f;

        ulong value;
        switch (additional)
        {
            case < 24:
                value = (ulong)additional;
                break;
            case 24:
                value = data[position++];
                break;
            case 25:
                value = ((ulong)data[position] << 8) | data[position + 1];
                position += 2;
                break;
            case 26:
                value = ((ulong)data[position] << 24) | ((ulong)data[position + 1] << 16)
                        | ((ulong)data[position + 2] << 8) | data[position + 3];
                position += 4;
                break;
            case 27:
                value = 0;
                for (var i = 0; i < 8; i++) value = (value << 8) | data[position + i];
                position += 8;
                break;
            default:
                throw new FormatException("Unsupported CBOR length encoding.");
        }

        return (major, value);
    }

    private static long GetInt(Dictionary<long, object> map, long key)
        => map.TryGetValue(key, out var value) && value is long l ? l : throw new FormatException($"Missing COSE key {key}.");

    private static byte[]? GetBytes(Dictionary<long, object> map, long key)
        => map.TryGetValue(key, out var value) && value is byte[] b ? b : null;

    private static byte[] Decode(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new FormatException("Empty value.");

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            var s = value.Replace('-', '+').Replace('_', '/');
            s = (s.Length % 4) switch
            {
                2 => s + "==",
                3 => s + "=",
                _ => s
            };
            return Convert.FromBase64String(s);
        }
    }
}
