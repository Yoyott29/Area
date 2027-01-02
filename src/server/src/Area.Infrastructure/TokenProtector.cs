using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Area.Infrastructure.Entities;
using Microsoft.Extensions.Configuration;

namespace Area.Infrastructure;

/// <summary>
/// Encrypts the provider tokens stored in user_services with AES-256-GCM. The key never lives in
/// the database. Blob layout: [key version: 1 byte][nonce: 12 bytes][ciphertext][tag: 16 bytes].
/// The version byte is also authenticated, so a blob only opens with the key it names.
/// </summary>
public sealed class TokenProtector
{
    /// <summary>Configuration key; the TOKEN_ENCRYPTION_KEY environment variable is the fallback.</summary>
    public const string KeyConfigKey = "Area:TokenEncryption:Key";

    public const string KeyEnvironmentVariable = "TOKEN_ENCRYPTION_KEY";

    /// <summary>Configuration section holding the keys by version, for a rotation.</summary>
    public const string KeysConfigSection = "Area:TokenEncryption:Keys";

    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 1 + NonceSize;

    private readonly IReadOnlyDictionary<byte, byte[]> _keys;

    /// <summary>Keys by version. Encryption always uses the highest version; decryption uses the
    /// version written in the blob, so old rows stay readable while a new key is rolled out.</summary>
    public TokenProtector(IReadOnlyDictionary<byte, byte[]> keys)
    {
        if (keys.Count == 0)
        {
            throw new ArgumentException("At least one token encryption key is required.", nameof(keys));
        }
        foreach (var (version, key) in keys)
        {
            if (version == 0 || key.Length != KeySize)
            {
                throw new ArgumentException($"Token key v{version} must be a non-zero version and 32 bytes.");
            }
        }
        _keys = keys.ToDictionary(k => k.Key, k => k.Value.ToArray());
        CurrentVersion = keys.Keys.Max();
    }

    public byte CurrentVersion { get; }

    /// <summary>
    /// Builds the protector from configuration, failing with a message that says what to set. The key in
    /// <see cref="KeyEnvironmentVariable"/> / <see cref="KeyConfigKey"/> is version 1; each entry under
    /// <see cref="KeysConfigSection"/> is named by its version (Area:TokenEncryption:Keys:2, or
    /// Area__TokenEncryption__Keys__2 in the environment). The highest version signs new tokens, all of
    /// them open the old ones.
    /// </summary>
    public static TokenProtector FromConfiguration(IConfiguration configuration)
    {
        var keys = new Dictionary<byte, byte[]>();

        // The web host loads environment variables into configuration, so both names arrive here.
        var single = configuration[KeyConfigKey];
        if (string.IsNullOrWhiteSpace(single))
        {
            single = configuration[KeyEnvironmentVariable];
        }
        if (!string.IsNullOrWhiteSpace(single))
        {
            keys[1] = ParseKey(single, KeyEnvironmentVariable);
        }

        foreach (var entry in configuration.GetSection(KeysConfigSection).GetChildren())
        {
            if (string.IsNullOrWhiteSpace(entry.Value))
            {
                continue;
            }
            var name = $"{KeysConfigSection}:{entry.Key}";
            if (!byte.TryParse(entry.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version == 0)
            {
                throw new InvalidOperationException($"{name} must be named by a key version from 1 to 255.");
            }
            if (!keys.TryAdd(version, ParseKey(entry.Value, name)))
            {
                throw new InvalidOperationException($"Token key version {version} is defined twice, see {name}.");
            }
        }

        if (keys.Count == 0)
        {
            throw new InvalidOperationException(
                $"{KeyEnvironmentVariable} is not set. OAuth tokens cannot be stored without it. "
                + "Generate one with: openssl rand -base64 32");
        }
        return new TokenProtector(keys);
    }

    private static byte[] ParseKey(string encoded, string name)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(encoded.Trim());
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{name} is not valid base64.");
        }
        if (key.Length != KeySize)
        {
            throw new InvalidOperationException($"{name} must decode to 32 bytes, got {key.Length}.");
        }
        return key;
    }

    public byte[] Encrypt(string plaintext)
    {
        var clear = Encoding.UTF8.GetBytes(plaintext);
        var blob = new byte[HeaderSize + clear.Length + TagSize];
        blob[0] = CurrentVersion;
        var nonce = blob.AsSpan(1, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_keys[CurrentVersion], TagSize);
        aes.Encrypt(nonce, clear, blob.AsSpan(HeaderSize, clear.Length), blob.AsSpan(blob.Length - TagSize),
            blob.AsSpan(0, 1));
        return blob;
    }

    /// <summary>Throws CryptographicException on any tampering, truncation or wrong key; never
    /// returns a partial or empty plaintext in that case.</summary>
    public string Decrypt(byte[] blob)
    {
        if (blob.Length < HeaderSize + TagSize)
        {
            throw new CryptographicException("Encrypted token is truncated.");
        }
        if (!_keys.TryGetValue(blob[0], out var key))
        {
            throw new CryptographicException($"No token key for version {blob[0]}.");
        }

        var clear = new byte[blob.Length - HeaderSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(blob.AsSpan(1, NonceSize), blob.AsSpan(HeaderSize, clear.Length),
            blob.AsSpan(blob.Length - TagSize), clear, blob.AsSpan(0, 1));
        return Encoding.UTF8.GetString(clear);
    }

    /// <summary>The only writer of the token columns: KeyVersion comes from the same byte as the blob.</summary>
    public void SetTokens(UserService service, string accessToken, string? refreshToken)
    {
        service.AccessTokenEnc = Encrypt(accessToken);
        service.RefreshTokenEnc = refreshToken is null ? null : Encrypt(refreshToken);
        service.KeyVersion = service.AccessTokenEnc[0];
    }

    public string ReadAccessToken(UserService service) => Open(service, service.AccessTokenEnc, "access");

    public string? ReadRefreshToken(UserService service) =>
        service.RefreshTokenEnc is null ? null : Open(service, service.RefreshTokenEnc, "refresh");

    private string Open(UserService service, byte[] blob, string kind)
    {
        try
        {
            return Decrypt(blob);
        }
        catch (CryptographicException exception)
        {
            // The fix is known and single: consent again. Say it, so a lost key does not read like a server fault.
            throw new TokenUnreadableException(
                $"The {kind} token of service '{service.ServiceId}' for user {service.UserId} cannot be read; "
                + "connect this service again from the Services page.",
                exception);
        }
    }
}
