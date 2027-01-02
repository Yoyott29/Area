using System.Security.Claims;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

/// <summary>
/// The provider page the browser must open, to connect a service or to sign in, and the time after which
/// that attempt is refused.
/// </summary>
public sealed record AuthorizationStartResponse(string AuthorizationUrl, DateTimeOffset ExpiresAt);

/// <summary>The account that was just connected to a service, with the scopes it granted. Never carries a token.</summary>
public sealed record ConnectionResponse(
    string ServiceId, string ExternalAccount, string? Scopes, DateTimeOffset? ExpiresAt, string Status);

/// <summary>
/// One service and the caller's connection to it. status is connected, needs_reconnect or not_connected.
/// credential names what the service's nodes run on for this user: user_grant (an outside sign-in),
/// api_key (a stored key), deployment_token or none. externalAccount is null for a stored key. Never
/// carries a token or a key.
/// </summary>
public sealed record ConnectionStatusResponse(
    string ServiceId, bool Connectable, string Status, string? ExternalAccount, string Credential);

/// <summary>
/// Body of PUT /connections/{serviceId}: the API key to store, 1 to 4096 visible ASCII characters. Spaces
/// around it are dropped.
/// </summary>
public sealed record StoreApiKeyRequest(string ApiKey);

public static class ConnectionEndpoints
{
    public const int MaxApiKeyLength = 4096;

    private const string StoreKeyExample = """{ "apiKey": "your-api-key" }""";

    public static IEndpointRouteBuilder MapConnectionEndpoints(this IEndpointRouteBuilder app)
    {
        var connections = app.MapGroup("/connections").WithTags("Connections");

        connections.MapGet("/", List)
            .RequireAuthorization()
            .WithName("ListConnections")
            .WithSummary("Connection status of every service the user can connect, and which credential its nodes use.")
            .WithDescription(
                "Lists every service of the catalogue that is connected by OAuth2 or by an API key, with the caller's connection status, the connected account, and the credential its nodes would run on. "
                + "Nothing to send but the bearer token. connectable is about the OAuth2 sign-in: false means no provider is configured on this server. "
                + "A listed service whose auth in GET /about.json is not oauth2 takes a key instead, sent with PUT /connections/{serviceId}. No token and no key is ever returned.")
            .Produces(StatusCodes.Status401Unauthorized);

        // The bearer token travels in a header, which a browser navigation cannot set. So start
        // answers 200 with the URL (the client opens it) instead of a 302 the client could not follow.
        connections.MapGet("/{serviceId}/start", Start)
            .RequireAuthorization()
            .WithName("StartConnection")
            .WithSummary("Begin the OAuth2 authorization of a service; returns the provider URL to open.")
            .WithDescription(
                "Starts connecting the caller's account of the service named in the path, for example github or gmail. "
                + "The client opens authorizationUrl in a browser before expiresAt; the provider then sends the user to GET /connections/callback. "
                + "A service with no OAuth2 provider configured on this server answers 404.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        connections.MapPut("/{serviceId}", StoreKey)
            .RequireAuthorization()
            .WithName("StoreServiceKey")
            .WithSummary("Store the API key of a service that is connected with one, in place of the previous key.")
            .WithDescription(
                "Connects the caller to the service named in the path with the API key of the body. The key is stored encrypted and never returned; it is not tried against the service. "
                + "The answer is 204 with an empty body, and GET /connections then says connected with the credential api_key. Storing again replaces the key; DELETE /connections/{serviceId} removes it. "
                + "An unknown service answers 404 with the code unknown_service, a service that takes no key answers 409 with the code service_takes_no_key, and an unusable key answers 400.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer(DocumentStoreKey);

        // The user gives the service its grant back: the stored account is removed, and the provider is
        // told first when it publishes a revocation endpoint.
        connections.MapDelete("/{serviceId}", Disconnect)
            .RequireAuthorization()
            .WithName("DisconnectService")
            .WithSummary("Disconnect one service: forget its stored account and revoke its grant when the provider can be told.")
            .WithDescription(
                "Removes the caller's stored account of the service named in the path, so its nodes fall back to the deployment's credential (github) or stop with not_connected (gmail). "
                + "When the provider publishes a revocation endpoint, as Google does, the grant is revoked there before the row is dropped; a provider without one, like a GitHub OAuth App, keeps a token that stops being used here. "
                + "The answer is 204 with an empty body, and the connection disappears from GET /connections. A service with no stored connection answers 404 with the code service_not_connected, which is also the answer of a second delete.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Opened by the provider's redirect, so there is no bearer token: the one-shot state
        // created by start says which user this is.
        connections.MapGet("/callback", Callback)
            .WithName("CompleteConnection")
            .WithSummary("Where the provider sends the user back; stores the tokens of the connected account.")
            .WithDescription(
                "Opened by the provider's redirect, never called by a client: the provider supplies state, and code or error. "
                + "No bearer token is needed because the one-time state, created by GET /connections/{serviceId}/start, says which user is connecting. "
                + "It stores the tokens encrypted and returns the connected account, never a token.")
            .WithoutBearer()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Results<Ok<List<ConnectionStatusResponse>>, UnauthorizedHttpResult>> List(
        ClaimsPrincipal user,
        [FromServices] INodeRegistry registry,
        [FromServices] ConnectionStatuses statuses,
        [FromServices] ApiKeyConnections keys,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var services = registry.Services.Where(s => s.Auth == AuthKind.OAuth2 || keys.Accepts(s)).Select(s => s.Id);
        var listed = await statuses.ListAsync(userId, services, ct);
        return TypedResults.Ok(listed
            .Select(s => new ConnectionStatusResponse(
                s.ServiceId, s.Connectable, s.Status, s.ExternalAccount, s.Credential))
            .ToList());
    }

    private static async Task<Results<Ok<AuthorizationStartResponse>, ProblemHttpResult, UnauthorizedHttpResult>> Start(
        string serviceId,
        ClaimsPrincipal user,
        [FromServices] OAuthFlow flow,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var started = await flow.StartAsync(userId, serviceId, ct);
        return started is null
            ? Problem(StatusCodes.Status404NotFound, "service_not_connectable",
                $"No OAuth2 provider is configured for '{serviceId}'.")
            : TypedResults.Ok(new AuthorizationStartResponse(started.AuthorizationUrl, started.ExpiresAt));
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult, UnauthorizedHttpResult>> StoreKey(
        string serviceId,
        StoreApiKeyRequest body,
        ClaimsPrincipal user,
        [FromServices] INodeRegistry registry,
        [FromServices] ApiKeyConnections keys,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        if (registry.Services.FirstOrDefault(s => s.Id == serviceId) is not { } service)
        {
            return Problem(StatusCodes.Status404NotFound, "unknown_service", $"There is no service '{serviceId}'.");
        }
        if (!keys.Accepts(service))
        {
            return Problem(StatusCodes.Status409Conflict, "service_takes_no_key",
                $"The service '{serviceId}' is not connected with an API key.");
        }
        var apiKey = body.ApiKey?.Trim();
        if (CheckApiKey(apiKey) is { } error)
        {
            return ValidationProblems.From([error]);
        }
        // The token is valid, but the account may have been deleted since.
        return await keys.StoreAsync(userId, serviceId, apiKey!, ct)
            ? TypedResults.NoContent()
            : TypedResults.Unauthorized();
    }

    // A key travels in an HTTP header, so only visible ASCII can work. Null when the key is usable; the
    // messages never repeat it.
    private static ValidationError? CheckApiKey(string? apiKey)
    {
        const string path = "apiKey";
        var field = ValidationParams.Of((ValidationParams.Field, path));
        return apiKey switch
        {
            null => new(path, ValidationCodes.MissingField, "Le champ apiKey est obligatoire.", field),
            "" => new(path, ValidationCodes.EmptyValue, "Le champ apiKey ne peut pas être vide : saisissez une valeur.", field),
            { Length: > MaxApiKeyLength } => new(path, ValidationCodes.OutOfRange,
                $"Le champ apiKey doit contenir entre 1 et {MaxApiKeyLength} caractères.",
                ValidationParams.Of((ValidationParams.Field, path), (ValidationParams.Min, 1),
                    (ValidationParams.Max, MaxApiKeyLength), (ValidationParams.Unit, ValidationParams.Characters))),
            _ when apiKey.Any(c => c is < '!' or > '~') => new(path, ValidationCodes.BadFormat,
                "La clé d'API ne peut contenir ni espace, ni accent, ni retour à la ligne.", field),
            _ => null,
        };
    }

    private static Task DocumentStoreKey(
        OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (operation.RequestBody?.Content?["application/json"] is { } media)
        {
            media.Examples = new Dictionary<string, IOpenApiExample>
            {
                ["example1"] = new OpenApiExample { Summary = "Une clé d'API", Value = JsonNode.Parse(StoreKeyExample) },
            };
        }
        return Task.CompletedTask;
    }

    private static async Task<Results<NoContent, ProblemHttpResult, UnauthorizedHttpResult>> Disconnect(
        string serviceId,
        ClaimsPrincipal user,
        [FromServices] ConnectionRemovals removals,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        return await removals.DisconnectAsync(userId, serviceId, ct)
            ? TypedResults.NoContent()
            : Problem(StatusCodes.Status404NotFound, "service_not_connected",
                $"No account is connected to '{serviceId}'.");
    }

    private static async Task<Results<Ok<ConnectionResponse>, ProblemHttpResult>> Callback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        [FromServices] OAuthFlow flow,
        CancellationToken ct)
    {
        try
        {
            var connected = await flow.CompleteAsync(state, code, error, ct);
            return TypedResults.Ok(new ConnectionResponse(
                connected.ServiceId,
                connected.ExternalAccount,
                connected.Scopes,
                connected.ExpiresAt,
                connected.Status));
        }
        catch (OAuthException exception)
        {
            // Messages are ours and carry no secret; provider text never reaches the client.
            return exception switch
            {
                OAuthCallbackException => Problem(400, "invalid_callback", exception.Message),
                OAuthInvalidGrantException => Problem(400, "invalid_grant", exception.Message),
                OAuthRejectedException { ProviderError: "access_denied" } =>
                    Problem(403, "access_denied", "The user refused the access request."),
                OAuthTransientException => Problem(503, "provider_unavailable",
                    "The provider is unreachable or failing, try again later."),
                _ => Problem(502, "provider_rejected", "The provider rejected the request."),
            };
        }
    }

    private static ProblemHttpResult Problem(int status, string code, string detail) =>
        TypedResults.Problem(
            detail: detail,
            statusCode: status,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
