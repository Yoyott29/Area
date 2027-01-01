namespace Area.Infrastructure.OAuth;

// What can go wrong in the OAuth2 flow, split by what the caller should do about it.
// No message ever carries a token, a code or a provider response body.

public abstract class OAuthException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The callback request itself is wrong: unknown, expired or replayed state, no code.</summary>
public sealed class OAuthCallbackException(string message) : OAuthException(message);

/// <summary>The provider refused the code or the refresh token (invalid_grant). Retrying cannot help.</summary>
public sealed class OAuthInvalidGrantException() : OAuthException("The provider refused the grant (invalid_grant).");

/// <summary>The provider answered with another error, or with something unusable.</summary>
public sealed class OAuthRejectedException(string providerError)
    : OAuthException($"The provider rejected the request ({providerError}).")
{
    /// <summary>Short machine code such as access_denied; "unknown" when the provider sent none.</summary>
    public string ProviderError { get; } = providerError;
}

/// <summary>Unreachable, timed out, 5xx or 429: worth retrying later, the connection is still good.</summary>
public sealed class OAuthTransientException(string message, Exception? inner = null) : OAuthException(message, inner);

/// <summary>No connection for this user and service, or its provider is not configured any more.</summary>
public sealed class ConnectionMissingException(string serviceId)
    : OAuthException($"No usable connection for service '{serviceId}'.");

/// <summary>The row is flagged needs_reconnect: the user must run the authorization again. The caller that
/// knows why the grant is lost passes its own sentence, so the run reports the cause and not just the code.</summary>
public sealed class ReconnectRequiredException(string serviceId, string? message = null)
    : OAuthException(message ?? $"Service '{serviceId}' needs to be reconnected.");
