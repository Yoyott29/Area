using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Area.Infrastructure.OAuth;

/// <summary>Who signed in, as the identity provider's userinfo endpoint says.</summary>
public sealed record LoginIdentity(string Subject, string? Email, bool EmailVerified);

/// <summary>The provider proved who the user is, but AREA will not sign them in: a short reason code.</summary>
public sealed class LoginRefusedException(string code, string message) : OAuthException(message)
{
    /// <summary>no_email or account_exists.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// The identity providers a user can sign in with (OpenID Connect). Configuration lives under
/// Area:Login:{provider}, with the same keys as Area:OAuth: ClientId, ClientSecret, RedirectUri (the API's
/// /auth/oidc/callback), and optionally the endpoints and Scopes ("openid email profile" for google).
/// A provider is on once its ClientId is set, and it must have a userinfo endpoint.
/// WebCallbackUrl is the page of the web client the browser is sent back to after the provider.
/// </summary>
public sealed class LoginProviders
{
    public const string Section = "Area:Login";
    public const string WebCallbackKey = "Area:Web:LoginCallbackUrl";

    private readonly Dictionary<string, OAuthProvider> _byId;

    public LoginProviders(IEnumerable<OAuthProvider> providers, string? webCallbackUrl)
    {
        _byId = providers.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var provider in _byId.Values.Where(p => p.UserInfoEndpoint is null))
        {
            throw new InvalidOperationException(
                $"Login provider '{provider.Id}' needs a UserInfoEndpoint: it is where the user's identity is read.");
        }
        if (_byId.Count > 0 && string.IsNullOrWhiteSpace(webCallbackUrl))
        {
            throw new InvalidOperationException(
                $"Login providers are configured but {WebCallbackKey} is not: set the web page the browser returns to.");
        }
        WebCallbackUrl = _byId.Count > 0 ? OAuthProviders.Url("login", "WebCallbackUrl", webCallbackUrl!.Trim()) : null;
    }

    /// <summary>The provider ids, sorted, for the login page buttons.</summary>
    public IReadOnlyList<string> Ids => [.. _byId.Keys.Order(StringComparer.Ordinal)];

    public IReadOnlyCollection<OAuthProvider> All => _byId.Values;

    public string? WebCallbackUrl { get; }

    public OAuthProvider? ById(string id) => _byId.GetValueOrDefault(id);

    /// <summary>A section whose ClientId is empty stays off, whatever its other keys say: compose can then
    /// prefill the redirect address without switching the provider on.</summary>
    public static LoginProviders FromConfiguration(IConfiguration configuration) => new(
        configuration.GetSection(Section).GetChildren()
            .Where(section => !string.IsNullOrWhiteSpace(section["ClientId"]))
            .Select(section => OAuthProviders.Parse(section, OAuthProviderDefaults.ForLogin(section.Key.ToLowerInvariant())))
            .OfType<OAuthProvider>(),
        configuration[WebCallbackKey]);
}

/// <summary>
/// Signing in with an identity provider: the authorization code flow with PKCE, like OAuthFlow, but the
/// state belongs to nobody yet and the result is an AREA user, not a stored token. The provider's tokens
/// are used once to read who the user is, then dropped.
/// </summary>
public sealed class LoginFlow(AreaDb db, LoginProviders providers, OAuthTokenClient client, TimeProvider clock)
{
    /// <summary>Marks a login state in oauth_states, so the connection callback and this one never
    /// accept each other's state.</summary>
    public const string StatePrefix = "login:";

    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Null when no login provider has this id.</summary>
    public async Task<StartedAuthorization?> StartAsync(string providerId, CancellationToken ct)
    {
        if (providers.ById(providerId) is not { } provider)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var state = new OAuthState
        {
            State = OAuthFlow.RandomToken(),
            UserId = null,
            ServiceId = StatePrefix + provider.Id,
            CodeVerifier = OAuthFlow.RandomToken(),
            RedirectUri = provider.RedirectUri,
            ExpiresAt = now + StateLifetime,
        };
        await db.OAuthStates.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        db.OAuthStates.Add(state);
        await db.SaveChangesAsync(ct);
        return new StartedAuthorization(OAuthFlow.AuthorizationUrl(provider, state), state.ExpiresAt);
    }

    /// <summary>Spends the state, reads the identity and returns the user it signs in, created on first login.</summary>
    public async Task<User> CompleteAsync(string? state, string? code, string? providerError, CancellationToken ct)
    {
        var pending = string.IsNullOrEmpty(state)
            ? null
            : await db.OAuthStates.AsNoTracking().FirstOrDefaultAsync(s => s.State == state, ct);
        // Single use, and when two callbacks race only the one whose DELETE removed the row goes on.
        if (pending is null || await db.OAuthStates.Where(s => s.State == state).ExecuteDeleteAsync(ct) != 1)
        {
            throw new OAuthCallbackException("Unknown or already used state.");
        }
        if (pending.ExpiresAt <= clock.GetUtcNow())
        {
            throw new OAuthCallbackException("The sign-in expired, start again.");
        }
        if (!string.IsNullOrEmpty(providerError))
        {
            throw new OAuthRejectedException(providerError == "access_denied" ? providerError : "provider_error");
        }
        // A connection state (it has a user, and a service id) is never a login.
        if (string.IsNullOrEmpty(code) || pending.UserId is not null || !pending.ServiceId.StartsWith(StatePrefix, StringComparison.Ordinal)
            || providers.ById(pending.ServiceId[StatePrefix.Length..]) is not { } provider)
        {
            throw new OAuthCallbackException("The callback cannot be completed.");
        }

        var tokens = await client.ExchangeCodeAsync(provider, code, pending.CodeVerifier, pending.RedirectUri, ct);
        var identity = await client.GetIdentityAsync(provider, tokens.AccessToken, ct);
        return await SignInAsync(provider.Id, identity, ct);
    }

    // Known identity: its user. Unknown identity: a new account, or the existing account with the same email
    // when the provider vouches for that email. An unverified email never takes over an existing account.
    private async Task<User> SignInAsync(string providerId, LoginIdentity identity, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var linked = await db.UserIdentities.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Provider == providerId && i.Subject == identity.Subject, ct);
            if (linked is not null)
            {
                return await db.Users.FirstAsync(u => u.Id == linked.UserId, ct);
            }

            var email = (identity.Email ?? "").Trim().ToLowerInvariant();
            if (email.Length is 0 or > 254 || !email.Contains('@'))
            {
                throw new LoginRefusedException("no_email", "The provider did not give an email address.");
            }
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
            if (user is not null && !identity.EmailVerified)
            {
                throw new LoginRefusedException("account_exists",
                    "An account already uses this email: sign in with its password.");
            }
            if (user is null)
            {
                user = new User
                {
                    Id = Guid.NewGuid(),
                    Email = email,
                    EmailConfirmedAt = identity.EmailVerified ? clock.GetUtcNow() : null,
                };
                db.Users.Add(user);
            }
            db.UserIdentities.Add(new UserIdentity { UserId = user.Id, Provider = providerId, Subject = identity.Subject });
            try
            {
                await db.SaveChangesAsync(ct);
                return user;
            }
            catch (DbUpdateException e) when (attempt == 0 && e.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
            {
                // A parallel first login created the account or the link first: go around once and find it.
                db.ChangeTracker.Clear();
            }
        }
    }
}
