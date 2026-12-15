using System.Security.Claims;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Area.Api.Endpoints;

// Answer of GET /connections/{serviceId}/start: the page the browser must open.
public sealed record AuthorizationStartResponse(string AuthorizationUrl, DateTimeOffset ExpiresAt);

// Answer of GET /connections/callback: the connected account, never a token.
public sealed record ConnectionResponse(
    string ServiceId, string ExternalAccount, string? Scopes, DateTimeOffset? ExpiresAt, string Status);

// One item of GET /connections. Status: connected, needs_reconnect or not_connected. Credential: the token the
// service's nodes run on for this user, user_grant, deployment_token or none.
public sealed record ConnectionStatusResponse(
    string ServiceId, bool Connectable, string Status, string? ExternalAccount, string Credential);

public static class ConnectionEndpoints
{
    public static IEndpointRouteBuilder MapConnectionEndpoints(this IEndpointRouteBuilder app)
    {
        var connections = app.MapGroup("/connections").WithTags("Connections");

        connections.MapGet("/", List)
            .RequireAuthorization()
            .WithName("ListConnections")
            .WithSummary("Connection status of every OAuth2 service, and which credential its nodes use.")
            .Produces(StatusCodes.Status401Unauthorized);

        // The bearer token travels in a header, which a browser navigation cannot set. So start
        // answers 200 with the URL (the client opens it) instead of a 302 the client could not follow.
        connections.MapGet("/{serviceId}/start", Start)
            .RequireAuthorization()
            .WithName("StartConnection")
            .WithSummary("Begin the OAuth2 authorization of a service; returns the provider URL to open.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Opened by the provider's redirect, so there is no bearer token: the one-shot state
        // created by start says which user this is.
        connections.MapGet("/callback", Callback)
            .WithName("CompleteConnection")
            .WithSummary("Where the provider sends the user back; stores the tokens of the connected account.")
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
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var oauthServices = registry.Services.Where(s => s.Auth == AuthKind.OAuth2).Select(s => s.Id);
        var listed = await statuses.ListAsync(userId, oauthServices, ct);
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
