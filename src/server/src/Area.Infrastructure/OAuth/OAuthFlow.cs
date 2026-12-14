using System.Security.Cryptography;
using System.Text;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Area.Infrastructure.OAuth;

public sealed record StartedAuthorization(string AuthorizationUrl, DateTimeOffset ExpiresAt);

/// <summary>A connected account as the API shows it. Never carries a token.</summary>
public sealed record ConnectedService(
    string ServiceId, string ExternalAccount, string? Scopes, DateTimeOffset? ExpiresAt, string Status);

/// <summary>
/// The authorization code flow with PKCE (S256): Start stores a one-shot state and builds the
/// provider URL, Complete spends that state, trades the code for tokens and saves them encrypted.
/// </summary>
public sealed class OAuthFlow(
    AreaDb db, TokenProtector protector, OAuthProviders providers, OAuthTokenClient client, TimeProvider clock)
{
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Stored as ExternalAccount when the provider has no userinfo endpoint: one connection per user
    /// and service, and a reconnect updates it instead of adding a second row.</summary>
    public const string DefaultAccount = "default";

    /// <summary>Null when no configured provider serves this service.</summary>
    public async Task<StartedAuthorization?> StartAsync(Guid userId, string serviceId, CancellationToken ct)
    {
        if (providers.ForService(serviceId) is not { } provider)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var verifier = RandomToken();
        var state = new OAuthState
        {
            State = RandomToken(),
            UserId = userId,
            ServiceId = serviceId,
            CodeVerifier = verifier,
            RedirectUri = provider.RedirectUri,
            ExpiresAt = now + StateLifetime,
        };
        // Abandoned authorizations would pile up otherwise: sweep the expired ones as we go.
        await db.OAuthStates.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        db.OAuthStates.Add(state);
        await db.SaveChangesAsync(ct);
        return new StartedAuthorization(AuthorizationUrl(provider, state), state.ExpiresAt);
    }

    public async Task<ConnectedService> CompleteAsync(
        string? state, string? code, string? providerError, CancellationToken ct)
    {
        var pending = string.IsNullOrEmpty(state)
            ? null
            : await db.OAuthStates.AsNoTracking().FirstOrDefaultAsync(s => s.State == state, ct);
        // Delete first: the state is single use even when the exchange fails, and when two
        // callbacks race only the one whose DELETE removed the row goes on.
        if (pending is null || await db.OAuthStates.Where(s => s.State == state).ExecuteDeleteAsync(ct) != 1)
        {
            throw new OAuthCallbackException("Unknown or already used state.");
        }
        if (pending.ExpiresAt <= clock.GetUtcNow())
        {
            throw new OAuthCallbackException("The authorization expired, start again.");
        }
        if (!string.IsNullOrEmpty(providerError))
        {
            throw new OAuthRejectedException(providerError == "access_denied" ? providerError : "provider_error");
        }
        if (string.IsNullOrEmpty(code) || pending.UserId is not { } userId
            || providers.ForService(pending.ServiceId) is not { } provider)
        {
            throw new OAuthCallbackException("The callback cannot be completed.");
        }

        var tokens = await client.ExchangeCodeAsync(provider, code, pending.CodeVerifier, pending.RedirectUri, ct);
        var account = await client.GetAccountAsync(provider, tokens.AccessToken, ct) ?? DefaultAccount;
        var service = await SaveAsync(userId, provider, account, tokens, ct);
        return new ConnectedService(
            service.ServiceId, service.ExternalAccount, service.Scopes, service.ExpiresAt, service.Status);
    }

    // Upsert on (user, service, account). A refresh token the provider did not repeat is kept.
    private async Task<UserService> SaveAsync(
        Guid userId, OAuthProvider provider, string account, OAuthTokens tokens, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var service = await db.UserServices.FirstOrDefaultAsync(
                s => s.UserId == userId && s.ServiceId == provider.ServiceId && s.ExternalAccount == account, ct);
            var isNew = service is null;
            service ??= new UserService { UserId = userId, ServiceId = provider.ServiceId, ExternalAccount = account };

            protector.SetTokens(service, tokens.AccessToken, tokens.RefreshToken ?? OldRefreshToken(service));
            service.ExpiresAt = tokens.ExpiresIn is { } lifetime ? clock.GetUtcNow() + lifetime : null;
            service.Scopes = tokens.Scopes ?? provider.Scopes;
            service.Status = "active";
            if (isNew)
            {
                db.UserServices.Add(service);
            }
            try
            {
                await db.SaveChangesAsync(ct);
                return service;
            }
            catch (DbUpdateException e) when (isNew && attempt == 0 && e.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
            {
                // A parallel callback inserted the same account first: go around once and update its row.
                db.ChangeTracker.Clear();
            }
        }
    }

    private string? OldRefreshToken(UserService service)
    {
        if (service.RefreshTokenEnc is null)
        {
            return null;
        }
        try
        {
            return protector.ReadRefreshToken(service);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    internal static string AuthorizationUrl(OAuthProvider provider, OAuthState state)
    {
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(state.CodeVerifier)));
        var query = new List<KeyValuePair<string, string>>
        {
            new("response_type", "code"),
            new("client_id", provider.ClientId),
            new("redirect_uri", provider.RedirectUri),
            new("scope", provider.Scopes),
            new("state", state.State),
            new("code_challenge", challenge),
            new("code_challenge_method", "S256"),
        };
        query.AddRange(provider.AuthorizationParameters);
        var separator = provider.AuthorizationEndpoint.Contains('?') ? '&' : '?';
        return provider.AuthorizationEndpoint + separator
            + string.Join('&', query.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
    }

    // 32 random bytes: 43 characters, inside the 43-128 range RFC 7636 asks of a verifier.
    internal static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
