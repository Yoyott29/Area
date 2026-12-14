using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Area.Api.Auth;

/// <summary>
/// Carries a finished sign-in from the API's OIDC callback to the web client without putting the JWT in a
/// URL: the callback sends the browser back with a one-time code, and the web client trades that code,
/// with the state it started from, for the token (POST /auth/oidc/token). A code lives one minute and works
/// once. Kept in memory: a restart only drops sign-ins that are mid-way.
/// </summary>
public sealed class LoginHandoffs(TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, Handoff> _pending = new(StringComparer.Ordinal);

    public string Issue(Guid userId, string state)
    {
        var now = clock.GetUtcNow();
        foreach (var (key, handoff) in _pending)
        {
            if (handoff.ExpiresAt <= now)
            {
                _pending.TryRemove(key, out _);
            }
        }
        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        _pending[code] = new Handoff(userId, state, now + Lifetime);
        return code;
    }

    /// <summary>The user the code signs in. Taking the code spends it, even when the state does not match.</summary>
    public bool TryTake(string? code, string? state, out Guid userId)
    {
        userId = Guid.Empty;
        if (string.IsNullOrEmpty(code) || state is null || !_pending.TryRemove(code, out var handoff)
            || handoff.ExpiresAt <= clock.GetUtcNow()
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(handoff.State)))
        {
            return false;
        }
        userId = handoff.UserId;
        return true;
    }

    private sealed record Handoff(Guid UserId, string State, DateTimeOffset ExpiresAt);
}
