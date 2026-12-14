using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Primitives;

namespace Area.DemoIdp;

/// <summary>
/// The authorization code flow with PKCE (S256) for one client and one account:
/// /authorize shows the consent page, /authorize/consent issues the code, /token trades it,
/// /userinfo names the account. No handler logs or echoes a token, a code or the client secret.
/// </summary>
internal static class IdpEndpoints
{
    // Long enough for any real state or scope, short enough that a request cannot fill the memory.
    private const int MaxFieldLength = 512;

    // An S256 challenge is a SHA-256 digest: exactly 43 base64url characters.
    private static readonly Regex Challenge = new("^[A-Za-z0-9_-]{43}$", RegexOptions.Compiled);

    // RFC 7636: a verifier is 43 to 128 unreserved characters.
    private static readonly Regex Verifier = new("^[A-Za-z0-9._~-]{43,128}$", RegexOptions.Compiled);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Text("ok"));
        app.MapGet("/authorize", Authorize);
        app.MapPost("/authorize/consent", Consent);
        app.MapPost("/token", Token);
        app.MapGet("/userinfo", UserInfo);
    }

    private static IResult Authorize(HttpContext context, DemoIdpOptions options, IdpStore store)
    {
        var query = context.Request.Query;
        var clientId = query["client_id"].ToString();
        var redirectUri = query["redirect_uri"].ToString();
        var state = query["state"].ToString();
        var challenge = query["code_challenge"].ToString();
        var scope = query["scope"].ToString();

        // Nothing here redirects: until the client and the redirect URI are known good, the error stays on this page.
        if (!Same(clientId, options.ClientId))
        {
            return Problem("unknown_client");
        }
        if (!options.RedirectUris.Contains(redirectUri, StringComparer.Ordinal))
        {
            return Problem("unknown_redirect_uri");
        }
        // The flow needs response_type=code, a state to give back, and PKCE with S256 (plain is refused).
        if (query["response_type"] != "code" || state.Length is 0 or > MaxFieldLength || scope.Length > MaxFieldLength
            || query["code_challenge_method"] != "S256")
        {
            return Problem("unsupported_flow");
        }
        if (!Challenge.IsMatch(challenge))
        {
            return Problem("missing_challenge");
        }

        var pending = new PendingAuthorization(clientId, redirectUri, challenge, scope);
        store.Pending.Add(state, pending, IdpStore.PendingLifetime);
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";
        return Results.Content(ConsentPage.Render(options, pending, state), "text/html; charset=utf-8");
    }

    private static async Task<IResult> Consent(HttpContext context, IdpStore store)
    {
        if (!context.Request.HasFormContentType)
        {
            return Problem("invalid_request");
        }
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var state = form["state"].ToString();
        var decision = form["decision"].ToString();

        if (!store.Pending.TryGet(state, out var pending))
        {
            return Problem("unknown_authorization");
        }
        // What comes back must be what /authorize carried; the stored values win, never the form's.
        if (!Same(form["client_id"].ToString(), pending.ClientId)
            || !Same(form["redirect_uri"].ToString(), pending.RedirectUri)
            || !Same(form["code_challenge"].ToString(), pending.CodeChallenge)
            || form["code_challenge_method"] != "S256")
        {
            return Problem("consent_mismatch");
        }
        if (decision is not ("approve" or "deny"))
        {
            return Problem("invalid_decision");
        }
        // One answer per authorization: the second of two racing submissions loses.
        if (!store.Pending.TryTake(state, out _))
        {
            return Problem("unknown_authorization");
        }

        if (decision == "deny")
        {
            return Results.Redirect(RedirectTo(pending.RedirectUri, ("error", "access_denied"), ("state", state)));
        }
        var code = IdpStore.RandomToken();
        store.Codes.Add(
            code,
            new IssuedCode(pending.ClientId, pending.RedirectUri, pending.CodeChallenge, pending.Scope,
                DemoIdpOptions.AccountSubject),
            IdpStore.CodeLifetime);
        return Results.Redirect(RedirectTo(pending.RedirectUri, ("code", code), ("state", state)));
    }

    private static async Task<IResult> Token(HttpContext context, DemoIdpOptions options, IdpStore store)
    {
        if (!context.Request.HasFormContentType)
        {
            return TokenError("invalid_request");
        }
        var form = await context.Request.ReadFormAsync(context.RequestAborted);

        // Both halves are always compared, so the answer does not tell which one was wrong.
        var clientOk = Same(form["client_id"].ToString(), options.ClientId);
        var secretOk = Same(form["client_secret"].ToString(), options.ClientSecret);
        if (!(clientOk & secretOk))
        {
            return TokenError("invalid_client");
        }

        return form["grant_type"].ToString() switch
        {
            "authorization_code" => ExchangeCode(form, store),
            "refresh_token" => Refresh(form, options, store),
            _ => TokenError("unsupported_grant_type"),
        };
    }

    private static IResult ExchangeCode(IFormCollection form, IdpStore store)
    {
        // Taking the code spends it, whatever follows: a wrong verifier cannot be retried on the same code.
        if (!store.Codes.TryTake(form["code"].ToString(), out var issued)
            || !Same(issued.ClientId, form["client_id"].ToString())
            || !Same(issued.RedirectUri, form["redirect_uri"].ToString())
            || !VerifierMatches(form["code_verifier"].ToString(), issued.CodeChallenge))
        {
            return TokenError("invalid_grant");
        }

        var refresh = IdpStore.RandomToken();
        store.RefreshTokens.Add(
            refresh, new RefreshGrant(issued.ClientId, issued.Subject, issued.Scope), IdpStore.RefreshLifetime);
        return Results.Json(
            TokenBody(IssueAccessToken(store, issued.Subject, issued.Scope), issued.Scope, refresh),
            statusCode: StatusCodes.Status200OK);
    }

    private static IResult Refresh(IFormCollection form, DemoIdpOptions options, IdpStore store)
    {
        if (!store.RefreshTokens.TryGet(form["refresh_token"].ToString(), out var grant)
            || !Same(grant.ClientId, options.ClientId))
        {
            return TokenError("invalid_grant");
        }
        // The refresh token stays valid and is not repeated: the client keeps the one it has.
        return Results.Json(
            TokenBody(IssueAccessToken(store, grant.Subject, grant.Scope), grant.Scope, null),
            statusCode: StatusCodes.Status200OK);
    }

    private static IResult UserInfo(HttpContext context, DemoIdpOptions options, IdpStore store)
    {
        var header = context.Request.Headers.Authorization.ToString();
        const string scheme = "Bearer ";
        var token = header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? header[scheme.Length..].Trim() : "";
        if (token.Length == 0 || !store.AccessTokens.TryGet(token, out var grant))
        {
            context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return Results.Json(new { error = "invalid_token" }, statusCode: StatusCodes.Status401Unauthorized);
        }
        return Results.Json(new { sub = grant.Subject, email = options.AccountEmail, name = options.AccountName });
    }

    private static string IssueAccessToken(IdpStore store, string subject, string scope)
    {
        var token = IdpStore.RandomToken();
        store.AccessTokens.Add(token, new AccessGrant(subject, scope), IdpStore.AccessLifetime);
        return token;
    }

    // access_token is a JSON string and expires_in a number: the shape OAuthTokenClient reads.
    private static Dictionary<string, object> TokenBody(string accessToken, string scope, string? refreshToken)
    {
        var body = new Dictionary<string, object>
        {
            ["access_token"] = accessToken,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)IdpStore.AccessLifetime.TotalSeconds,
        };
        if (refreshToken is not null)
        {
            body["refresh_token"] = refreshToken;
        }
        if (scope.Length > 0)
        {
            body["scope"] = scope;
        }
        return body;
    }

    // RFC 7636: the challenge is BASE64URL(SHA256(verifier)).
    private static bool VerifierMatches(string verifier, string challenge) =>
        Verifier.IsMatch(verifier) && Same(IdpStore.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), challenge);

    private static IResult Problem(string code) => Results.Json(
        new { type = "about:blank", title = code, status = StatusCodes.Status400BadRequest, code },
        statusCode: StatusCodes.Status400BadRequest,
        contentType: "application/problem+json");

    private static IResult TokenError(string error) =>
        Results.Json(new { error }, statusCode: StatusCodes.Status400BadRequest);

    private static string RedirectTo(string redirectUri, params (string Name, string Value)[] parameters) =>
        redirectUri + (redirectUri.Contains('?') ? '&' : '?')
        + string.Join('&', parameters.Select(p => $"{Uri.EscapeDataString(p.Name)}={Uri.EscapeDataString(p.Value)}"));

    // Compares digests, so the time taken does not depend on how many leading characters were right.
    private static bool Same(string left, string right) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(left)), SHA256.HashData(Encoding.UTF8.GetBytes(right)));
}
