using System.Security.Cryptography;

namespace Area.DemoIdp;

/// <summary>An /authorize request waiting for the user's answer, keyed by its state.</summary>
internal sealed record PendingAuthorization(string ClientId, string RedirectUri, string CodeChallenge, string Scope);

/// <summary>An authorization code: single use, bound to the client, the redirect URI and the PKCE challenge.</summary>
internal sealed record IssuedCode(
    string ClientId, string RedirectUri, string CodeChallenge, string Scope, string Subject);

internal sealed record AccessGrant(string Subject, string Scope);

internal sealed record RefreshGrant(string ClientId, string Subject, string Scope);

/// <summary>
/// Everything the provider remembers, in memory only: nothing is written anywhere and nothing survives
/// a restart. Every map is bounded and its entries expire.
/// </summary>
internal sealed class IdpStore(TimeProvider clock)
{
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    public ExpiringMap<PendingAuthorization> Pending { get; } = new(clock, 1_000);

    public ExpiringMap<IssuedCode> Codes { get; } = new(clock, 1_000);

    public ExpiringMap<AccessGrant> AccessTokens { get; } = new(clock, 10_000);

    public ExpiringMap<RefreshGrant> RefreshTokens { get; } = new(clock, 10_000);

    /// <summary>32 random bytes, base64url: unguessable and safe in a URL.</summary>
    public static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
