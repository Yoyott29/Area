using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Infrastructure.Runs;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

/// <summary>
/// One execution of any of the caller's automations. areaName is the automation's name today; branch is the
/// side of the condition that ran, then or else, and null when no condition was evaluated. durationMs goes
/// from createdAt to finishedAt, so it includes the time spent in the queue and between retries; it is null
/// until the run ends. errorCode is the code of the error that ended the run or its last failed attempt.
/// </summary>
public sealed record RunSummary(
    Guid Id,
    Guid AreaId,
    string AreaName,
    string Status,
    string? Branch,
    string EventKey,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? FinishedAt,
    long? DurationMs,
    string? ErrorCode,
    RunStepResponse[] Steps);

/// <summary>One page of runs, newest first. Send nextCursor back as cursor to read the next page; it is null on the last one.</summary>
public sealed record RunPage(RunSummary[] Items, string? NextCursor);

/// <summary>The runs created on one UTC day. total also counts the runs that have not ended; failed counts failed and dead_letter.</summary>
public sealed record RunDay(DateOnly Date, int Total, int Succeeded, int Failed);

/// <summary>
/// The caller's figures over the last 30 UTC days, today included. totalRuns also counts the runs that have
/// not ended; failedRuns counts failed and dead_letter. successRate is succeededRuns divided by the runs that
/// ended, from 0 to 1, and null while none has. runsPerDay holds every day, oldest first, even without runs.
/// </summary>
public sealed record StatsResponse(int TotalRuns, int SucceededRuns, int FailedRuns, double? SuccessRate, RunDay[] RunsPerDay);

public static class RunEndpoints
{
    private const int StatsDays = 30;

    private const int DefaultLimit = 20;
    private const int MaxLimit = 50;

    public const string RunPageAnswer = """
        {
          "items": [
            {
              "id": "5c1d8e47-92b3-4d6a-8f1e-7a2b9c3d4e50",
              "areaId": "c4a9e3d2-18b7-4f60-b5a1-92d7e6f03b18",
              "areaName": "Prévenir quand alice ouvre une issue",
              "status": "succeeded",
              "branch": "then",
              "eventKey": "poll:2026-12-13T09:10:00.0000000+00:00",
              "createdAt": "2026-12-13T09:10:00+00:00",
              "nextAttemptAt": null,
              "finishedAt": "2026-12-13T09:10:01.25+00:00",
              "durationMs": 1250,
              "errorCode": null,
              "steps": [
                { "nodeId": "trigger", "nodeType": "github.new_issue", "status": "succeeded", "attempts": 1,
                  "errorCode": null, "errorMessage": null },
                { "nodeId": "is_alice", "nodeType": "core.condition", "status": "succeeded", "attempts": 1,
                  "errorCode": null, "errorMessage": null },
                { "nodeId": "notify_alice", "nodeType": "ntfy.send_notification", "status": "succeeded", "attempts": 1,
                  "errorCode": null, "errorMessage": null }
              ]
            }
          ],
          "nextCursor": "639327498000000000_5c1d8e4792b34d6a8f1e7a2b9c3d4e50"
        }
        """;

    public static IEndpointRouteBuilder MapRunEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/runs", List)
            .WithTags("Runs")
            .RequireAuthorization()
            .WithName("ListRuns")
            .WithSummary("The executions of all the caller's automations, newest first.")
            .WithDescription(
                "Lists the runs of every automation of the caller with their steps, one page at a time. "
                + "Reduce the list with areaId and status; an areaId that is unknown or belongs to another user gives an empty page. "
                + "To read on, repeat the request with the same filters and the nextCursor of the answer as cursor.")
            .Produces(StatusCodes.Status401Unauthorized)
            .AddOpenApiOperationTransformer(DocumentList);
        app.MapGet("/stats", Stats)
            .WithTags("Runs")
            .RequireAuthorization()
            .WithName("GetStats")
            .WithSummary("The caller's run figures over the last 30 days.")
            .WithDescription(
                "Returns the runs per day, the success rate and the number of failures over all the caller's automations, "
                + "for the last 30 UTC days including today. Nothing to send but the bearer token. "
                + "A run counts on the day it was created, and a deleted automation takes its runs out of the figures.")
            .Produces(StatusCodes.Status401Unauthorized);
        return app;
    }

    // The parameters are parsed here, not by the binder: a bad value then gets the same 400 body as the other routes.
    private static async Task<Results<Ok<RunPage>, ValidationProblem>> List(
        ClaimsPrincipal user,
        [FromServices] RunReadStore store,
        CancellationToken ct,
        [FromQuery] string? areaId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? limit = null,
        [FromQuery] string? cursor = null)
    {
        var errors = new List<ValidationError>();

        Guid? area = null;
        if (areaId != null)
        {
            if (Guid.TryParse(areaId, out var parsed))
            {
                area = parsed;
            }
            else
            {
                errors.Add(new ValidationError("areaId", ValidationCodes.BadFormat,
                    "Le paramètre areaId doit être l'identifiant d'une automatisation (un UUID).",
                    ValidationParams.Of((ValidationParams.Field, "areaId"))));
            }
        }

        if (status != null && !RunStatuses.All.Contains(status))
        {
            var allowed = string.Join(", ", RunStatuses.All);
            errors.Add(new ValidationError("status", ValidationCodes.NotAllowed,
                $"Le paramètre status doit valoir l'une de ces valeurs : {allowed}.",
                ValidationParams.Of((ValidationParams.Field, "status"), (ValidationParams.Allowed, allowed))));
        }

        // Clamped like the limit of GET /areas/{id}/runs.
        var take = DefaultLimit;
        if (limit != null)
        {
            if (int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requested))
            {
                take = Math.Clamp(requested, 1, MaxLimit);
            }
            else
            {
                errors.Add(new ValidationError("limit", ValidationCodes.InvalidLimit,
                    $"Le paramètre limit doit être un nombre entier, entre 1 et {MaxLimit}.",
                    ValidationParams.Of((ValidationParams.Min, 1), (ValidationParams.Max, MaxLimit))));
            }
        }

        RunCursor? after = null;
        if (cursor != null && !TryReadCursor(cursor, out after))
        {
            errors.Add(new ValidationError("cursor", ValidationCodes.BadFormat,
                "Le paramètre cursor doit être le nextCursor d'une réponse précédente.",
                ValidationParams.Of((ValidationParams.Field, "cursor"))));
        }

        if (errors.Count > 0)
        {
            return ValidationProblems.From(errors);
        }

        var page = await store.ListAsync(user.UserId(), new RunFilter(area, status), after, take, ct);
        return TypedResults.Ok(new RunPage(
            page.Runs.Select(ToSummary).ToArray(),
            page.Next is { } next ? WriteCursor(next) : null));
    }

    private static async Task<Ok<StatsResponse>> Stats(
        ClaimsPrincipal user,
        [FromServices] RunReadStore store,
        TimeProvider clock,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var days = await store.CountByDayAsync(user.UserId(), today, StatsDays, ct);

        var succeeded = days.Sum(d => d.Succeeded);
        var failed = days.Sum(d => d.Failed);
        var ended = succeeded + failed;
        return TypedResults.Ok(new StatsResponse(
            days.Sum(d => d.Total),
            succeeded,
            failed,
            ended == 0 ? null : Math.Round((double)succeeded / ended, 4),
            days.Select(d => new RunDay(d.Date, d.Total, d.Succeeded, d.Failed)).ToArray()));
    }

    private static RunSummary ToSummary(RunRead run) => new(
        run.Id,
        run.AreaId,
        run.AreaName,
        run.Status,
        run.Branch,
        run.EventKey,
        run.CreatedAt,
        run.NextAttemptAt,
        run.FinishedAt,
        // created_at may come from the database's clock and finished_at from the worker's: never below zero.
        run.FinishedAt is { } finished ? Math.Max(0, (long)(finished - run.CreatedAt).TotalMilliseconds) : null,
        run.ErrorCode,
        run.Steps
            .Select(s => new RunStepResponse(s.NodeId, s.NodeType, s.Status, s.Attempts, s.ErrorCode, s.ErrorMessage))
            .ToArray());

    // "<UTC ticks>_<run id>". Opaque to clients; it grants nothing, the store filters on the user either way.
    private static string WriteCursor(RunCursor cursor) =>
        string.Create(CultureInfo.InvariantCulture, $"{cursor.CreatedAt.UtcTicks}_{cursor.Id:N}");

    private static bool TryReadCursor(string text, out RunCursor? cursor)
    {
        cursor = null;
        var parts = text.Split('_');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.Ticks
            || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return false;
        }
        cursor = new RunCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }

    // The binder sees strings (see List); the document tells clients what they really hold.
    private static Task DocumentList(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        Describe("areaId", "Only the runs of this automation.",
            new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" });
        Describe("status", "Only the runs in this status.",
            new OpenApiSchema { Type = JsonSchemaType.String, Enum = RunStatuses.All.Select(s => (JsonNode)s).ToList() });
        Describe("limit", $"How many runs to return, from 1 to {MaxLimit} (default {DefaultLimit}). Values outside the range are clamped.",
            new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" });
        Describe("cursor", "The nextCursor of the previous page. Leave it out to read the first page.",
            new OpenApiSchema { Type = JsonSchemaType.String });

        if (operation.Responses?["200"].Content?["application/json"] is { } media)
        {
            media.Examples = new Dictionary<string, IOpenApiExample>
            {
                ["example1"] = new OpenApiExample
                {
                    Summary = "Un run passé par la branche then, et une page suivante",
                    Value = JsonNode.Parse(RunPageAnswer),
                },
            };
        }
        return Task.CompletedTask;

        void Describe(string name, string description, OpenApiSchema schema)
        {
            if (operation.Parameters?.FirstOrDefault(p => p.Name == name) is OpenApiParameter parameter)
            {
                parameter.Description = description;
                parameter.Schema = schema;
            }
        }
    }
}
