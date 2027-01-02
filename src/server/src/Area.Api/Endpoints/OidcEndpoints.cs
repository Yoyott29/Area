using Area.Api.Auth;
using Area.Infrastructure;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Area.Api.Endpoints;

/// <summary>The ids of the identity providers the login page offers. Empty when none is configured.</summary>
public sealed record LoginProvidersResponse(IReadOnlyList<string> Providers);

/// <summary>Body of POST /auth/oidc/token: the one-time code and the state the web client started from.</summary>
public sealed record LoginTokenRequest(string Code, string State);

/// <summary>
/// What GET /auth/oidc/{providerId}/start answers to a signing-in client: the provider page to open, the time
/// after which that attempt is refused, the client the sign-in was started for, and the address the server
/// will send that client back to with the one-time code.
/// </summary>
public sealed record LoginStartResponse(
    string AuthorizationUrl,
    DateTimeOffset ExpiresAt,
    string Client,
    string ReturnUrl);

/// <summary>
/// Sign in with an identity provider (OpenID Connect). The client asks start for the provider URL and opens
/// it; the provider sends the browser to callback, which finds or creates the user and sends the browser on to
/// the address configured for that client with a one-time code; the client trades it at token for our JWT.
/// A web browser sends nothing about itself; the phone app sends client=mobile to be sent back to the app.
/// </summary>
public static class OidcEndpoints
{
    public static IEndpointRouteBuilder MapOidcEndpoints(this IEndpointRouteBuilder app)
    {
        var oidc = app.MapGroup("/auth/oidc").WithTags("Auth");

        oidc.MapGet("/providers", Providers)
            .WithName("ListLoginProviders")
            .WithSummary("The identity providers a user can sign in with.")
            .WithDescription(
                "Returns the ids of the identity providers configured on this server, sorted, for the buttons of the login page. "
                + "Nothing to send; the list is empty when only email and password can be used.")
            .WithoutBearer()
            .DocumentMethodNotAllowed();

        oidc.MapGet("/{providerId}/start", Start)
            .WithName("StartLogin")
            .WithSummary("Begin signing in with an identity provider; returns the provider URL to open.")
            .WithDescription(
                "Starts a sign-in with the provider named in the path, an id taken from GET /auth/oidc/providers; an unknown id answers 404 with the code login_provider_unknown. "
                + "A phone app sends client=mobile to be sent back to the app instead of to the web page: the server picks its own configured app address, and answers 409 with the code mobile_login_url_not_configured when it has none. Any other value, or none at all, means the web page; a name that is not web or mobile answers 400 with the code login_client_unknown. "
                + "The client opens authorizationUrl in the browser before expiresAt, and keeps the state parameter of that URL to check it against the one that comes back. "
                + "returnUrl is the address this server sends that client back to, read from its configuration: no request chooses it. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // Opened by the provider's redirect. It always answers with a redirect to the client that started the
        // sign-in: a one-time code on success, an error code otherwise, both in the fragment so no server logs them.
        oidc.MapGet("/callback", Callback)
            .WithName("CompleteLogin")
            .WithSummary("Where the provider sends the user back; redirects to the signing-in client with a one-time code.")
            .WithDescription(
                "Opened by the identity provider's redirect, never called by a client: the provider supplies state, and code or error. "
                + "It redirects the browser to the address configured for the client that started that sign-in (the web page, or the app address of a sign-in started with client=mobile), with a one-time code and the state in the URL fragment, or with an error code when the sign-in failed. "
                + "It answers 400 only when no identity provider is configured on this server. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        oidc.MapPost("/token", Token)
            .WithName("LoginToken")
            .WithSummary("Trade the one-time code of a finished sign-in for an access token.")
            .WithDescription(
                "Ends a sign-in: send the one-time code and the state of that sign-in, and get an access token like the one of POST /auth/login. "
                + "A code lives one minute and works once; an unknown, spent or expired code, or a state that does not match, answers 401. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .Produces(StatusCodes.Status401Unauthorized)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        return app;
    }

    private static Ok<LoginProvidersResponse> Providers([FromServices] LoginProviders? providers) =>
        TypedResults.Ok(new LoginProvidersResponse(providers?.Ids ?? []));

    private static async Task<Results<Ok<LoginStartResponse>, ProblemHttpResult>> Start(
        string providerId,
        [FromQuery] string? client,
        [FromServices] LoginFlow flow,
        [FromServices] LoginProviders providers,
        CancellationToken ct)
    {
        // A request names a client, never an address: only web and mobile are read, and each one is answered
        // with the address this server has configured for it.
        var kind = LoginClients.Normalize(client);
        if (kind is null)
        {
            return Problem(StatusCodes.Status400BadRequest, "login_client_unknown",
                $"Unknown client '{client}': a sign-in is started for {string.Join(" or ", LoginClients.Known)}.");
        }
        if (providers.ById(providerId) is null)
        {
            return Problem(StatusCodes.Status404NotFound, "login_provider_unknown",
                $"No identity provider '{providerId}' is configured for sign-in.");
        }
        if (providers.CallbackFor(kind) is not { } returnUrl)
        {
            return Problem(StatusCodes.Status409Conflict, "mobile_login_url_not_configured",
                $"This server has no app address to return to: set {LoginProviders.MobileCallbackKey}.");
        }

        var started = await flow.StartAsync(providerId, kind, ct);
        return started is null
            ? Problem(StatusCodes.Status404NotFound, "login_provider_unknown",
                $"No identity provider '{providerId}' is configured for sign-in.")
            : TypedResults.Ok(new LoginStartResponse(started.AuthorizationUrl, started.ExpiresAt, kind, returnUrl));
    }

    private static async Task<Results<RedirectHttpResult, ProblemHttpResult>> Callback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        [FromServices] LoginFlow flow,
        [FromServices] LoginProviders providers,
        [FromServices] LoginHandoffs handoffs,
        CancellationToken ct)
    {
        // Which client started this sign-in, read from the state row and never from the request. An unknown,
        // spent or connection state counts as web, so a browser that comes back late still lands on its page.
        var target = providers.CallbackFor(await flow.ClientOfAsync(state, ct)) ?? providers.WebCallbackUrl;
        if (target is not { } web)
        {
            return Problem(StatusCodes.Status400BadRequest, "invalid_callback", "No sign-in is configured.");
        }
        try
        {
            var user = await flow.CompleteAsync(state, code, error, ct);
            return TypedResults.Redirect(Fragment(web, ("code", handoffs.Issue(user.Id, state!)), ("state", state!)));
        }
        catch (OAuthException exception)
        {
            // Our codes only: the provider's text never reaches the browser.
            var reason = exception switch
            {
                LoginRefusedException refused => refused.Code,
                OAuthCallbackException => "invalid_callback",
                OAuthInvalidGrantException => "invalid_grant",
                OAuthRejectedException { ProviderError: "access_denied" } => "access_denied",
                OAuthTransientException => "provider_unavailable",
                _ => "provider_rejected",
            };
            return TypedResults.Redirect(Fragment(web, ("error", reason)));
        }
    }

    private static async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult>> Token(
        LoginTokenRequest body,
        [FromServices] LoginHandoffs handoffs,
        [FromServices] AreaDb db,
        TokenService tokens,
        CancellationToken ct)
    {
        if (!handoffs.TryTake(body.Code, body.State, out var userId)
            || await db.Users.FindAsync([userId], ct) is not { } user)
        {
            return TypedResults.Unauthorized();
        }
        return TypedResults.Ok(tokens.Issue(user, DateTimeOffset.UtcNow));
    }

    private static string Fragment(string url, params (string Name, string Value)[] values) =>
        url + "#" + string.Join('&', values.Select(v => $"{Uri.EscapeDataString(v.Name)}={Uri.EscapeDataString(v.Value)}"));

    // Also the shape of the 429 of the rate limiter (AuthRateLimiting), so every rejection reads the same.
    internal static ProblemHttpResult Problem(int status, string code, string detail) =>
        TypedResults.Problem(
            detail: detail,
            statusCode: status,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}