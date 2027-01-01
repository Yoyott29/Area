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
/// The clients a sign-in can be started for. A name selects a return address the server has in its
/// configuration; a request carries a name, never an address.
/// </summary>
public static class LoginClients
{
    public const string Web = "web";
    public const string Mobile = "mobile";

    /// <summary>The names a start accepts, in the order the refusal lists them.</summary>
    public static readonly IReadOnlyList<string> Known = [Web, Mobile];

    /// <summary>Blank is web, a known name is itself, an unknown name is null so the endpoint refuses it.</summary>
    public static string? Normalize(string? client) =>
        string.IsNullOrWhiteSpace(client)
            ? Web
            : Known.FirstOrDefault(name => name.Equals(client.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The identity providers a user can sign in with (OpenID Connect). Configuration lives under
/// Area:Login:{provider}, with the same keys as Area:OAuth: ClientId, ClientSecret, RedirectUri (the API's
/// /auth/oidc/callback), and optionally the endpoints and Scopes ("openid email profile" for google).
/// A provider is on once its ClientId is set, and it must have a userinfo endpoint.
/// WebCallbackUrl is the page of the web client the browser is sent back to after the provider. It is
/// server configuration only: Area:Web:LoginCallbackUrl, and optionally more entries in Area:Web:LoginCallbackUrls
/// (comma-separated, or a list). Every entry is checked when the providers are built, so a bad one stops the
/// start: https, or http on localhost or 127.0.0.1. No request ever supplies a return address.
/// MobileCallbackUrl is the address the phone app is sent back to instead, for a sign-in started with
/// client=mobile: Area:Mobile:LoginCallbackUrl. It is optional: a stack with no mobile app starts without
/// it, and a start that asks for client=mobile answers 409. When it is set it is checked at start like a
/// web entry: https, http on localhost or 127.0.0.1, or an app scheme with a host, area://login/callback.
/// </summary>
public sealed class LoginProviders
{
    public const string Section = "Area:Login";
    public const string WebCallbackKey = "Area:Web:LoginCallbackUrl";
    public const string WebCallbackListKey = "Area:Web:LoginCallbackUrls";
    public const string MobileCallbackKey = "Area:Mobile:LoginCallbackUrl";

    private readonly Dictionary<string, OAuthProvider> _byId;

    public LoginProviders(IEnumerable<OAuthProvider> providers, string? webCallbackUrl, string? webCallbackUrls = null,
        string? mobileCallbackUrl = null)
    {
        _byId = providers.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var provider in _byId.Values.Where(p => p.UserInfoEndpoint is null))
        {
            throw new InvalidOperationException(
                $"Login provider '{provider.Id}' needs a UserInfoEndpoint: it is where the user's identity is read.");
        }

        // The single key keeps its place first, so it stays the target for whoever only ever set it.
        var entries = new List<(string Key, string Value)>();
        if (!string.IsNullOrWhiteSpace(webCallbackUrl))
        {
            entries.Add((WebCallbackKey, webCallbackUrl.Trim()));
        }
        entries.AddRange((webCallbackUrls ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => (WebCallbackListKey, value)));

        if (_byId.Count > 0 && entries.Count == 0)
        {
            throw new InvalidOperationException(
                $"Login providers are configured but {WebCallbackKey} is not: set the web page the browser returns to.");
        }
        // With no provider on, the value is never used, so it is not checked: a stack that does not sign in
        // with a provider keeps starting whatever PUBLIC_WEB_URL says.
        WebCallbackUrls = _byId.Count > 0 ? Validate(entries, false, "web callback URL", Ids) : [];
        WebCallbackUrl = WebCallbackUrls.Count > 0 ? WebCallbackUrls[0] : null;
        // The app address is optional, so that a stack without the phone app keeps starting. Set, it owes the
        // same check as a web entry, and a bad one stops the start.
        MobileCallbackUrl = _byId.Count > 0 && !string.IsNullOrWhiteSpace(mobileCallbackUrl)
            ? Validate([(MobileCallbackKey, mobileCallbackUrl.Trim())], true, "mobile callback URL", Ids)[0]
            : null;
    }

    /// <summary>The provider ids, sorted, for the login page buttons.</summary>
    public IReadOnlyList<string> Ids => [.. _byId.Keys.Order(StringComparer.Ordinal)];

    public IReadOnlyCollection<OAuthProvider> All => _byId.Values;

    /// <summary>The web page the browser is sent back to: the first allowed callback, never a request value.</summary>
    public string? WebCallbackUrl { get; }

    /// <summary>Every allowed web callback, checked, without duplicates, in configuration order.</summary>
    public IReadOnlyList<string> WebCallbackUrls { get; }

    /// <summary>The address the phone app is sent back to for a sign-in started with client=mobile, checked at
    /// start. Null when the setting is empty: the app then cannot sign in here and a start says so.</summary>
    public string? MobileCallbackUrl { get; }

    /// <summary>The address a sign-in started for that client ends at, or null when this server has none for
    /// it. Never an address read from a request.</summary>
    public string? CallbackFor(string client) => client == LoginClients.Mobile ? MobileCallbackUrl : WebCallbackUrl;

    private const string WebRule = "must use https, or http on localhost or 127.0.0.1";

    private const string MobileRule =
        "must use https, http on localhost or 127.0.0.1, or an app scheme with a host, such as area://login/callback";

    // Absolute, https, or http on localhost / 127.0.0.1 (a development machine). An app entry adds a private
    // scheme of its own: area://login/callback is the app asking to be opened, with a host like any URL, no
    // user info, and no fragment, because the one-time code is written into the fragment. javascript:alert(1)
    // has no host, so it stays refused for both. The message names the providers the value is for, the
    // setting it came from and the value itself.
    private static string? ProblemOf(string value, bool mobile)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return "is not an absolute URL";
        }
        if (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.Host is "localhost" or "127.0.0.1"))
        {
            return null;
        }
        var appScheme = mobile
                        && uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps
                        && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
        return appScheme ? null : mobile ? MobileRule : WebRule;
    }

    private static List<string> Validate(
        IEnumerable<(string Key, string Value)> entries, bool mobile, string setting, IReadOnlyList<string> providerIds)
    {
        var allowed = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            var uri = Uri.TryCreate(value, UriKind.Absolute, out var parsed) ? parsed : null;
            var problem = ProblemOf(value, mobile);
            if (problem is not null)
            {
                throw new InvalidOperationException(
                    $"Login {(providerIds.Count == 1 ? "provider" : "providers")} "
                    + $"{string.Join(", ", providerIds.Select(id => $"'{id}'"))}: {setting} '{value}' ({key}) {problem}.");
            }
            if (seen.Add(uri!.AbsoluteUri))
            {
                allowed.Add(value);
            }
        }
        return allowed;
    }

    public OAuthProvider? ById(string id) => _byId.GetValueOrDefault(id);

    /// <summary>A section whose ClientId is empty stays off, whatever its other keys say: compose can then
    /// prefill the redirect address without switching the provider on.</summary>
    public static LoginProviders FromConfiguration(IConfiguration configuration)
    {
        // The list is one comma-separated value (env var, .env) or indexed entries (JSON, Key__0, Key__1).
        var list = configuration.GetSection(WebCallbackListKey);
        var listed = new[] { list.Value }.Concat(list.GetChildren().Select(child => child.Value));
        return new(
            configuration.GetSection(Section).GetChildren()
                .Where(section => !string.IsNullOrWhiteSpace(section["ClientId"]))
                .Select(section => OAuthProviders.Parse(section, OAuthProviderDefaults.ForLogin(section.Key.ToLowerInvariant())))
                .OfType<OAuthProvider>(),
            configuration[WebCallbackKey],
            string.Join(',', listed.Where(value => !string.IsNullOrWhiteSpace(value))),
            configuration[MobileCallbackKey]);
    }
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

    /// <summary>Null when no login provider has this id. The client ('web' or 'mobile') is recorded with the
    /// state, so the callback knows where to send the result without a request ever naming an address.</summary>
    public async Task<StartedAuthorization?> StartAsync(string providerId, string client, CancellationToken ct)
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
            Client = client,
            ExpiresAt = now + StateLifetime,
        };
        await db.OAuthStates.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        db.OAuthStates.Add(state);
        await db.SaveChangesAsync(ct);
        return new StartedAuthorization(OAuthFlow.AuthorizationUrl(provider, state), state.ExpiresAt);
    }

    /// <summary>Which client a state was started for. Web for a state that is unknown, already spent, or a
    /// service connection, and for a login made before the app client existed.</summary>
    public async Task<string> ClientOfAsync(string? state, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(state))
        {
            return LoginClients.Web;
        }
        var stored = await db.OAuthStates.AsNoTracking()
            .Where(s => s.State == state)
            .Select(s => s.Client)
            .FirstOrDefaultAsync(ct);
        return stored == LoginClients.Mobile ? LoginClients.Mobile : LoginClients.Web;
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
