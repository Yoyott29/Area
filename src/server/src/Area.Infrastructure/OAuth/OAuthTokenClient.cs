using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Area.Infrastructure.OAuth;

/// <summary>What a token endpoint handed back. ExpiresIn is null when the provider did not say.</summary>
public sealed record OAuthTokens(string AccessToken, string? RefreshToken, TimeSpan? ExpiresIn, string? Scopes);

/// <summary>
/// Talks to the provider's endpoints and sorts every failure into an OAuthException: invalid_grant
/// (give up), another rejection (a bug or a config problem) or transient (try again later).
/// The HttpClient is injected, so tests give it a fake handler and need no network.
/// </summary>
public sealed partial class OAuthTokenClient(HttpClient http)
{
    // GitHub's userinfo carries both a login and, when public, an email: the login is the account name there.
    private static readonly string[] AccountFields = ["login", "email", "preferred_username", "sub"];

    // GitHub names its invalid_grant after the grant that failed.
    private static readonly string[] InvalidGrantErrors = ["invalid_grant", "bad_verification_code", "bad_refresh_token"];

    public Task<OAuthTokens> ExchangeCodeAsync(
        OAuthProvider provider, string code, string codeVerifier, string redirectUri, CancellationToken ct) =>
        TokensAsync(provider, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = codeVerifier,
        }, ct);

    public Task<OAuthTokens> RefreshAsync(OAuthProvider provider, string refreshToken, CancellationToken ct) =>
        TokensAsync(provider, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        }, ct);

    /// <summary>Tells the provider the access token is given back, the RFC 7009 way. Nothing is sent when
    /// the provider publishes no revocation endpoint. The answer says whether the provider took the grant
    /// back: one that is down, or that does not know the token anymore, says no and costs nothing, since a
    /// connection removed here leaves the database either way.</summary>
    public async Task<bool> RevokeAccessTokenAsync(OAuthProvider provider, string accessToken, CancellationToken ct)
    {
        if (provider.RevocationEndpoint is not { } endpoint)
        {
            return false;
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["token"] = accessToken,
                ["token_type_hint"] = "access_token",
                ["client_id"] = provider.ClientId,
                ["client_secret"] = provider.ClientSecret,
            }),
        };
        try
        {
            await SendAsync(request, ct);
            return true;
        }
        catch (OAuthException)
        {
            // Down, refusing, or the token is already dead: the caller drops the row the same way.
            return false;
        }
    }

    /// <summary>Whether the endpoint answers at all. Any answer under 500 counts, a 400 or a 405 included:
    /// the question is whether the provider can be reached, not whether it would accept a grant. A call that
    /// outlives <paramref name="ct"/> throws, so the caller decides how long it waits.</summary>
    public async Task<bool> IsReachableAsync(string endpoint, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, endpoint);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return (int)response.StatusCode < 500;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    /// <summary>The account label the UI shows (email, login), or null when the provider has no userinfo endpoint
    /// or no known field in it.</summary>
    public async Task<string?> GetAccountAsync(OAuthProvider provider, string accessToken, CancellationToken ct)
    {
        if (provider.UserInfoEndpoint is null)
        {
            return null;
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, provider.UserInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var body = await SendAsync(request, ct);
        foreach (var field in AccountFields)
        {
            if (body.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
            {
                return value.GetString()!.Trim();
            }
        }
        return null;
    }

    /// <summary>Who signed in, from the OpenID Connect userinfo endpoint: "sub" is required, "email" and
    /// "email_verified" are read when present.</summary>
    public async Task<LoginIdentity> GetIdentityAsync(OAuthProvider provider, string accessToken, CancellationToken ct)
    {
        if (provider.UserInfoEndpoint is null)
        {
            throw new OAuthRejectedException("no_userinfo");
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, provider.UserInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var body = await SendAsync(request, ct);

        var subject = Text(body, "sub") ?? throw new OAuthRejectedException("no_subject");
        // Google sends a boolean, a few providers send the string "true".
        var verified = body.TryGetProperty("email_verified", out var flag) && flag.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => string.Equals(flag.GetString(), "true", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
        return new LoginIdentity(subject.Trim(), Text(body, "email")?.Trim(), verified);
    }

    private async Task<OAuthTokens> TokensAsync(
        OAuthProvider provider, Dictionary<string, string> form, CancellationToken ct)
    {
        form["client_id"] = provider.ClientId;
        form["client_secret"] = provider.ClientSecret;
        using var request = new HttpRequestMessage(HttpMethod.Post, provider.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(form),
        };
        var body = await SendAsync(request, ct);

        // A success without an access token is never stored as an empty one.
        var access = Text(body, "access_token");
        if (access is null)
        {
            throw new OAuthRejectedException("no_access_token");
        }
        return new OAuthTokens(access, Text(body, "refresh_token"), ExpiresIn(body), Text(body, "scope"));
    }

    private async Task<JsonElement> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // The GitHub API refuses a request without a User-Agent.
        request.Headers.UserAgent.ParseAdd("area-server");
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException exception)
        {
            throw new OAuthTransientException("The provider could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new OAuthTransientException("The provider did not answer in time.", exception);
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (status >= 500 || status == 429)
            {
                throw new OAuthTransientException($"The provider answered {status}.");
            }

            var body = await ReadJsonAsync(response, ct);
            // Some providers report errors with a 200, so the body is checked on every status.
            if (body is { ValueKind: JsonValueKind.Object } json && Text(json, "error") is { } error)
            {
                throw InvalidGrantErrors.Contains(error)
                    ? new OAuthInvalidGrantException()
                    : new OAuthRejectedException(Code(error));
            }
            if (!response.IsSuccessStatusCode || body is not { ValueKind: JsonValueKind.Object } ok)
            {
                throw new OAuthRejectedException($"http_{status}");
            }
            return ok;
        }
    }

    private static async Task<JsonElement?> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement json, string name) =>
        json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    // expires_in is a number for most providers and a string for a few.
    private static TimeSpan? ExpiresIn(JsonElement json)
    {
        if (!json.TryGetProperty("expires_in", out var value))
        {
            return null;
        }
        var seconds = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out var n) => n,
            JsonValueKind.String when long.TryParse(value.GetString(), out var n) => n,
            _ => 0,
        };
        return seconds > 0 ? TimeSpan.FromSeconds(seconds) : null;
    }

    // The error code comes from a third party: keep it short and boring before it goes anywhere.
    private static string Code(string error) => SafeCode().IsMatch(error) ? error : "unknown";

    [GeneratedRegex("^[a-z_]{1,40}$")]
    private static partial Regex SafeCode();
}
