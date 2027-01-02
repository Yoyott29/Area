using Area.Engine.Runs;
using Area.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Area.Api.Endpoints;

/// <summary>
/// The incoming webhook of an automation. Public on purpose: the service that calls it has no account here, so
/// the automation id, a random UUID, is all that protects it.
/// </summary>
public static class HookEndpoints
{
    // Code of the 409 a webhook gets while its automation is disabled.
    public const string AreaPaused = "area_paused";

    public static IEndpointRouteBuilder MapHookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/hooks/{areaId:guid}", Receive)
            .WithTags("Hooks")
            .WithName("ReceiveHook")
            .WithSummary("Start an automation from another service.")
            .WithDescription(
                "Queues a run of the automation named in the path, for a service that calls a URL when something happens. "
                + "No token: whoever knows the address can call it, so treat it as a secret. GET /areas/{id} returns the full address as hookUrl. "
                + "The run polls the trigger at once like a manual one, so the reactions run only when it finds a new event; the body sent is ignored. "
                + "An unknown id answers 404, and a paused automation (enabled false) answers 409 with the code area_paused and queues nothing.")
            .WithoutBearer()
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    /// <summary>The address to give the calling service, on the API's public URL when one is configured.</summary>
    public static string UrlOf(Guid areaId, HttpRequest request, IConfiguration configuration)
    {
        var api = configuration[AuthEndpoints.ApiPublicUrlKey] is { Length: > 0 } configured
            ? configured.TrimEnd('/')
            : $"{request.Scheme}://{request.Host}{request.PathBase}";
        return $"{api}/hooks/{areaId}";
    }

    private static async Task<Results<Accepted<RunQueuedResponse>, NotFound, ProblemHttpResult>> Receive(
        Guid areaId,
        [FromServices] AreaDb db,
        CancellationToken ct)
    {
        var start = await WebhookEntry.StartAsync(db, areaId, DateTimeOffset.UtcNow, ct);
        if (!start.Found)
        {
            return TypedResults.NotFound();
        }
        if (start.RunId is not { } runId)
        {
            return TypedResults.Problem(
                detail: "Cette automatisation est en pause : réactivez-la pour que son webhook la démarre.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = AreaPaused });
        }
        return TypedResults.Accepted((string?)null, new RunQueuedResponse(runId, "queued"));
    }
}
