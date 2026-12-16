using System.Security.Claims;
using System.Text.Json;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Area.Api.Endpoints;

// Answer of GET /connections/{serviceId}/start: the page the browser must open.
public sealed record AuthorizationStartResponse(string AuthorizationUrl, DateTimeOffset ExpiresAt);

// Answer of GET /connections/callback: the connected account, never a token.
public sealed record ConnectionResponse(
    string ServiceId, string ExternalAccount, string? Scopes, DateTimeOffset? ExpiresAt, string Status);

// One connected account in GET /connections.
public sealed record ConnectionSummary(string ServiceId, string ExternalAccount, string Status, DateTimeOffset CreatedAt);

// Body of PUT /connections/{serviceId}: the pasted values by credential field key.
public sealed record PutConnectionRequest(Dictionary<string, string>? Credentials, string? Account);

public static class ConnectionEndpoints
{
    public static IEndpointRouteBuilder MapConnectionEndpoints(this IEndpointRouteBuilder app)
    {
        var connections = app.MapGroup("/connections").WithTags("Connections");

        connections.MapGet("", List)
            .RequireAuthorization()
            .WithName("ListConnections")
            .WithSummary("The services the user has connected.")
            .Produces(StatusCodes.Status401Unauthorized);

        connections.MapPut("/{serviceId}", Put)
            .RequireAuthorization()
            .WithName("PutConnection")
            .WithSummary("Connect an API key or webhook URL service by pasting its credentials.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        connections.MapDelete("/{serviceId}", Delete)
            .RequireAuthorization()
            .WithName("DeleteConnection")
            .WithSummary("Disconnect a service.")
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

    private static async Task<Results<Ok<AuthorizationStartResponse>, ProblemHttpResult, UnauthorizedHttpResult>> Start(
        string serviceId,
        ClaimsPrincipal user,
        [FromServices] OAuthFlow flow,
        [FromServices] INodeRegistry registry,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        // A service may reuse another one's connection (google_calendar uses gmail).
        var connectionId = registry.Services.FirstOrDefault(s => s.Id == serviceId)?.ConnectionServiceId ?? serviceId;
        var started = await flow.StartAsync(userId, connectionId, ct);
        return started is null
            ? Problem(StatusCodes.Status404NotFound, "service_not_connectable",
                $"No OAuth2 provider is configured for '{serviceId}'.")
            : TypedResults.Ok(new AuthorizationStartResponse(started.AuthorizationUrl, started.ExpiresAt));
    }

    private static async Task<Results<Ok<ConnectionSummary[]>, UnauthorizedHttpResult>> List(
        ClaimsPrincipal user, [FromServices] AreaDb db, CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var rows = await db.UserServices.AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderBy(s => s.CreatedAt)
            .Select(s => new ConnectionSummary(s.ServiceId, s.ExternalAccount, s.Status, s.CreatedAt))
            .ToArrayAsync(ct);
        return TypedResults.Ok(rows);
    }

    private static async Task<Results<Ok<ConnectionResponse>, ValidationProblem, ProblemHttpResult, UnauthorizedHttpResult>> Put(
        string serviceId,
        PutConnectionRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] TokenProtector protector,
        [FromServices] INodeRegistry registry,
        [FromServices] TimeProvider clock,
        CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var service = registry.Services.FirstOrDefault(s => s.Id == serviceId);
        if (service is null)
        {
            return Problem(StatusCodes.Status404NotFound, "unknown_service", $"Unknown service '{serviceId}'.");
        }
        if (service.Auth is not (AuthKind.ApiKey or AuthKind.WebhookUrl))
        {
            return Problem(StatusCodes.Status400BadRequest, "not_pasteable",
                "Ce service se connecte par autorisation OAuth, pas avec une clé.");
        }

        var fields = service.CredentialFields.Count > 0
            ? service.CredentialFields
            : [service.Auth == AuthKind.ApiKey
                ? new CredentialField("token", "Token / API key")
                : new CredentialField("webhook_url", "Webhook URL")];
        var values = new Dictionary<string, string>();
        var errors = new List<ValidationError>();
        foreach (var field in fields)
        {
            if (body.Credentials is not null && body.Credentials.TryGetValue(field.Key, out var value)
                && !string.IsNullOrWhiteSpace(value))
            {
                values[field.Key] = value.Trim();
            }
            else
            {
                errors.Add(new ValidationError($"credentials.{field.Key}", ValidationCodes.MissingField,
                    $"Le champ « {field.Label} » est obligatoire."));
            }
        }
        if (errors.Count > 0)
        {
            return ValidationProblems.From(errors);
        }

        var secret = fields.Count == 1 ? values[fields[0].Key] : JsonSerializer.Serialize(values);
        var account = string.IsNullOrWhiteSpace(body.Account) ? Hint(service, fields, values) : body.Account.Trim();
        if (account.Length > 200)
        {
            account = account[..200];
        }

        // Replace any previous connection of this service.
        await db.UserServices.Where(s => s.UserId == userId && s.ServiceId == serviceId).ExecuteDeleteAsync(ct);
        var row = new UserService
        {
            UserId = userId,
            ServiceId = serviceId,
            ExternalAccount = account,
            Status = "active",
            ExpiresAt = null,
            CreatedAt = clock.GetUtcNow(),
        };
        protector.SetTokens(row, secret, null);
        db.UserServices.Add(row);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new ConnectionResponse(serviceId, row.ExternalAccount, row.Scopes, null, row.Status));
    }

    private static async Task<Results<NoContent, NotFound, UnauthorizedHttpResult>> Delete(
        string serviceId, ClaimsPrincipal user, [FromServices] AreaDb db, CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var deleted = await db.UserServices.Where(s => s.UserId == userId && s.ServiceId == serviceId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    // What the UI shows for a pasted credential: the host of a URL, else the last 4 characters.
    private static string Hint(ServiceInfo service, IReadOnlyList<CredentialField> fields, Dictionary<string, string> values)
    {
        var first = values[fields[0].Key];
        if (Uri.TryCreate(first, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            return uri.Host;
        }
        return first.Length <= 4 ? "••••" : "••••" + first[^4..];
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
