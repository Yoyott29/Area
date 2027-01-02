namespace Area.Infrastructure.Entities;

// Connected services: the OAuth2 dance in progress, then the connected account
// with its tokens encrypted at rest (SEC-CRYPTO).

/// <summary>
/// A "Connect GitHub" click waiting for the provider's answer. Short lived: deleted
/// after the callback, or after ten minutes.
/// </summary>
public sealed class OAuthState
{
    /// <summary>Random value sent to the provider; the primary key on purpose.</summary>
    public string State { get; set; } = "";

    /// <summary>Null when the user logs in and connects a service in one go.</summary>
    public Guid? UserId { get; set; }

    /// <summary>'github', 'gmail', 'discord', ...</summary>
    public string ServiceId { get; set; } = "";

    /// <summary>PKCE secret, checked when the provider calls us back.</summary>
    public string CodeVerifier { get; set; } = "";

    public string RedirectUri { get; set; } = "";

    /// <summary>'web' or 'mobile' for a sign-in, so the callback sends the result to the client that started
    /// it. Null for a service connection, and for a sign-in recorded before the app client existed.</summary>
    public string? Client { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>A user's account on a third-party service, with its encrypted tokens.</summary>
public sealed class UserService
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>'github', 'gmail', 'discord', ...</summary>
    public string ServiceId { get; set; } = "";

    /// <summary>What the UI shows: the GitHub login, the Gmail address.</summary>
    public string ExternalAccount { get; set; } = "";

    /// <summary>AES-GCM, key kept outside the database (TokenProtector).</summary>
    public byte[] AccessTokenEnc { get; set; } = [];

    public byte[]? RefreshTokenEnc { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public string? Scopes { get; set; }

    /// <summary>'active' or 'needs_reconnect', checked by the database.</summary>
    public string Status { get; set; } = "active";

    /// <summary>Which encryption key was used, so keys can be rotated.</summary>
    public int KeyVersion { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }
}
