using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Core.Workflows;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

// The summaries of these records are the schema descriptions of /openapi.json, so they use the JSON names.
// The workflow document (definition) is specified in ADR 02.

/// <summary>
/// Body of POST /areas: the name of the automation, its workflow document and its settings. retryMaxAttempts is
/// the number of attempts a run gets, from 1 (never retried) to 6, or the server's own setting when absent;
/// notifyOnFailure mails the owner when a run fails, and is false when absent.
/// </summary>
public sealed record CreateAreaRequest(
    string Name, JsonElement Definition, int? RetryMaxAttempts = null, bool? NotifyOnFailure = null);

/// <summary>
/// Body of PATCH /areas/{id}: the fields to change. An absent field is left unchanged. retryMaxAttempts is the
/// number of attempts a run gets, from 1 (never retried) to 6; notifyOnFailure mails the owner when a run fails.
/// </summary>
public sealed record UpdateAreaRequest(
    bool? Enabled = null,
    string? Name = null,
    JsonElement? Definition = null,
    int? RetryMaxAttempts = null,
    bool? NotifyOnFailure = null);

/// <summary>
/// One automation in a list, without its workflow document. lastRunStatus and lastRunAt describe the
/// most recent run, whatever its status; both are null while the automation has no run.
/// </summary>
public sealed record AreaSummary(
    Guid Id,
    string Name,
    bool Enabled,
    string TriggerType,
    DateTimeOffset UpdatedAt,
    string? LastRunStatus,
    DateTimeOffset? LastRunAt);

/// <summary>
/// One automation with its full workflow document. lastRunStatus and lastRunAt describe the most recent
/// run, whatever its status; both are null while the automation has no run. retryMaxAttempts is absent while
/// the automation follows the server's own retry setting, and notifyOnFailure is absent while it is off.
/// hookUrl is the address to show the user: a POST to it starts the automation.
/// </summary>
public sealed record AreaResponse(
    Guid Id,
    string Name,
    bool Enabled,
    JsonElement Definition,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? LastRunStatus,
    DateTimeOffset? LastRunAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RetryMaxAttempts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NotifyOnFailure = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HookUrl = null);

/// <summary>One node of a run: its attempts and how it ended. The error fields are null unless the step failed.</summary>
public sealed record RunStepResponse(
    string NodeId,
    string NodeType,
    string Status,
    int Attempts,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>
/// One execution of an automation. errorCode is the code of the error that ended a failed or dead-lettered
/// run, and of the last failed attempt of a run waiting for a retry; the step that failed carries the same
/// code with its message, unless the run failed before reaching a node.
/// </summary>
public sealed record RunResponse(
    Guid Id,
    string Status,
    string EventKey,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? FinishedAt,
    string? ErrorCode,
    RunStepResponse[] Steps);

/// <summary>The run that was queued, by a manual trigger, a replay or an incoming webhook. The answer does not wait for it to execute.</summary>
public sealed record RunQueuedResponse(Guid Id, string Status);

public static class AreaEndpoints
{
    private const int DefaultRunLimit = 20;
    private const int MaxRunLimit = 50;

    // Code of the 409 a replay gets when the run is neither dead_letter nor failed.
    public const string RunNotDeadLetter = "run_not_dead_letter";

    public static IEndpointRouteBuilder MapAreaEndpoints(this IEndpointRouteBuilder app)
    {
        // Every /areas route needs a logged-in user (401 otherwise).
        var areas = app.MapGroup("/areas").WithTags("Areas").RequireAuthorization();

        areas.MapGet("", List)
            .WithName("ListAreas")
            .WithSummary("The logged-in user's automations.")
            .WithDescription(
                "Lists every automation of the caller, most recently created first, with the status and date of its last run. "
                + "Nothing to send but the bearer token; the workflow document is left out, read it with GET /areas/{id}.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPost("", Create)
            .WithName("CreateArea")
            .WithSummary("Create an automation from a workflow document.")
            .WithDescription(
                "Creates an automation, enabled at once, from a name of 1 to 100 characters and a workflow document made of node types published in GET /about.json. "
                + "An invalid name or workflow answers 400 with every error listed by its path in the body.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapGet("/{id:guid}", Get)
            .WithName("GetArea")
            .WithSummary("One automation with its workflow document.")
            .WithDescription(
                "Returns one automation of the caller with its full workflow document and its last run. "
                + "Supply its id in the path; an unknown id and another user's automation both answer 404.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPatch("/{id:guid}", Update)
            .WithName("UpdateArea")
            .WithSummary("Update an automation's name, workflow, or enabled state.")
            .WithDescription(
                "Changes the name, the workflow document or the enabled state of an automation; send only the fields to change, the others keep their value. "
                + "A definition replaces the whole workflow document and is validated as in POST /areas. A disabled automation is no longer polled.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapDelete("/{id:guid}", Delete)
            .WithName("DeleteArea")
            .WithSummary("Delete an automation.")
            .WithDescription(
                "Deletes an automation of the caller and its whole run history, for good. "
                + "Supply its id in the path; to stop it without losing the history, send enabled false with PATCH /areas/{id} instead.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapGet("/{id:guid}/runs", ListRuns)
            .WithName("ListAreaRuns")
            .WithSummary("The executions of an automation, newest first.")
            .WithDescription(
                "Lists the latest runs of an automation with their steps and errors. "
                + "Supply the automation id in the path and, if needed, limit in the query. A scheduled poll that found no new event leaves no run here.")
            .Produces(StatusCodes.Status401Unauthorized)
            .AddOpenApiOperationTransformer(DocumentLimit);
        areas.MapPost("/{id:guid}/runs", TriggerRun)
            .WithName("TriggerAreaRun")
            .WithSummary("Queue one execution of an automation now.")
            .WithDescription(
                "Queues a run of the automation without waiting for its next poll, even when it is disabled; there is no body to send. "
                + "The run polls the trigger like a scheduled one, so the reactions run only when it finds a new event. "
                + "The answer comes before the run executes: follow it with GET /areas/{id}/runs/{runId}.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapGet("/{id:guid}/dead-letters", ListDeadLetters)
            .WithName("ListAreaDeadLetters")
            .WithSummary("The executions of an automation that ended in dead_letter, newest first.")
            .WithDescription(
                "Lists the runs of an automation whose trigger could not be polled, after a permanent error or once every retry was spent. "
                + "Supply the automation id in the path and, if needed, limit in the query; each of these runs can be sent to the replay route.")
            .Produces(StatusCodes.Status401Unauthorized)
            .AddOpenApiOperationTransformer(DocumentLimit);
        areas.MapGet("/{id:guid}/runs/{runId:guid}", GetRun)
            .WithName("GetAreaRun")
            .WithSummary("One execution of an automation, with its steps and the error that ended it.")
            .WithDescription(
                "Returns one run with the status, attempts and error of each step, to follow a run that was just queued or to explain a failure. "
                + "Supply the automation id and the run id in the path; a run of another automation or another user answers 404.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPost("/{id:guid}/runs/{runId:guid}/replay", ReplayRun)
            .WithName("ReplayAreaRun")
            .WithSummary("Queue a dead-lettered or failed execution again, as the same run, from the step that failed.")
            .WithDescription(
                "Puts a dead_letter or failed run back in the queue under the same id, with the automation's current workflow and a full retry budget. "
                + "The steps that succeeded are kept, so the replay starts at the step that failed and never repeats an effect that was already recorded. "
                + "Supply the automation id and the run id in the path, no body. A run in any other status answers 409 with the code run_not_dead_letter.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // GET /runs and GET /stats: the same runs, across every automation of the user.
        app.MapRunEndpoints();

        // The public address other services call to start an automation.
        app.MapHookEndpoints();
        return app;
    }

    private static async Task<Ok<AreaSummary[]>> List(ClaimsPrincipal user, [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var areas = await db.Areas
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AreaSummary(
                a.Id,
                a.Name,
                a.Enabled,
                a.TriggerType,
                a.UpdatedAt,
                // The last run, as in ReadAsync: two subqueries of the same statement, so one round trip
                // and one snapshot. The id breaks a tie on CreatedAt, as in ListRuns.
                db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => r.Status).FirstOrDefault(),
                db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => (DateTimeOffset?)r.CreatedAt).FirstOrDefault()))
            .ToArrayAsync();
        return TypedResults.Ok(areas);
    }

    private static async Task<Results<Created<AreaResponse>, ValidationProblem, UnauthorizedHttpResult>> Create(
        CreateAreaRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] WorkflowValidator validator,
        [FromServices] INodeRegistry registry,
        [FromServices] IConfiguration configuration,
        HttpRequest request)
    {
        // The token is valid, but the account may have been deleted since.
        var userId = user.UserId();
        if (userId == null || !await db.Users.AnyAsync(u => u.Id == userId))
        {
            return TypedResults.Unauthorized();
        }

        var errors = validator.Validate(body.Definition);
        var name = body.Name?.Trim() ?? "";
        if (CheckName(name) is { } nameError)
        {
            errors.Add(nameError);
        }
        if (CheckRetry(body.RetryMaxAttempts) is { } retryError)
        {
            errors.Add(retryError);
        }
        if (errors.Count > 0)
        {
            // 400 with { "errors": { "definition.trigger.type": ["Le type de nœud ..."] },
            //            "codes":  { "definition.trigger.type": ["unknown_node_type"] } }
            return ValidationProblems.From(errors);
        }

        // The workflow is valid, so its trigger exists in the registry.
        var triggerType = body.Definition.GetProperty("trigger").GetProperty("type").ToString();
        var trigger = (ITriggerNode)registry.Find(triggerType)!;

        var now = DateTimeOffset.UtcNow;
        var area = new AreaRow
        {
            UserId = userId.Value,
            Name = name,
            Enabled = true,
            Definition = body.Definition.Clone(),
            // The scheduler reads these columns, not the JSON (ADR 02).
            TriggerType = triggerType,
            PollIntervalSeconds = Math.Max(60, (int)trigger.DefaultPollInterval.TotalSeconds), // the database refuses less than 60
            NextPollAt = now,
            RetryMaxAttempts = body.RetryMaxAttempts,
            NotifyOnFailure = body.NotifyOnFailure ?? false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Areas.Add(area);
        await db.SaveChangesAsync();

        return TypedResults.Created($"/areas/{area.Id}", WithHookUrl(ToResponse(area), request, configuration));
    }

    // Another user's automation gets 404 (not 403), so nobody can tell that the id exists.
    private static async Task<Results<Ok<AreaResponse>, NotFound>> Get(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] IConfiguration configuration,
        HttpRequest request)
    {
        var area = await ReadAsync(db, id, user.UserId());
        if (area == null)
        {
            return TypedResults.NotFound();
        }
        return TypedResults.Ok(WithHookUrl(area, request, configuration));
    }

    private static async Task<Results<Ok<AreaResponse>, NotFound, ValidationProblem>> Update(
        Guid id,
        UpdateAreaRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] WorkflowValidator validator,
        [FromServices] INodeRegistry registry,
        [FromServices] IConfiguration configuration,
        HttpRequest request)
    {
        var userId = user.UserId();
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }

        var errors = new List<ValidationError>();
        var name = body.Name?.Trim();
        if (name is not null && CheckName(name) is { } nameError)
        {
            errors.Add(nameError);
        }
        if (body.Definition is JsonElement definition)
        {
            errors.AddRange(validator.Validate(definition));
        }
        if (CheckRetry(body.RetryMaxAttempts) is { } retryError)
        {
            errors.Add(retryError);
        }
        if (errors.Count > 0)
        {
            return ValidationProblems.From(errors);
        }

        // The scheduler skips disabled automations.
        if (body.Enabled is bool enabled)
        {
            area.Enabled = enabled;
        }
        if (name is not null)
        {
            area.Name = name;
        }
        area.RetryMaxAttempts = body.RetryMaxAttempts ?? area.RetryMaxAttempts;
        area.NotifyOnFailure = body.NotifyOnFailure ?? area.NotifyOnFailure;
        var now = DateTimeOffset.UtcNow;
        if (body.Definition is JsonElement updatedDefinition)
        {
            var triggerType = updatedDefinition.GetProperty("trigger").GetProperty("type").GetString()!;
            var trigger = (ITriggerNode)registry.Find(triggerType)!;
            area.Definition = updatedDefinition.Clone();
            area.TriggerType = triggerType;
            area.PollIntervalSeconds = Math.Max(60, (int)trigger.DefaultPollInterval.TotalSeconds);
            area.NextPollAt = now;
        }
        area.UpdatedAt = now;
        await db.SaveChangesAsync();

        // Read back with the last run, so PATCH says the same as GET.
        return TypedResults.Ok(WithHookUrl((await ReadAsync(db, id, userId))!, request, configuration));
    }

    private static async Task<Results<NoContent, NotFound>> Delete(Guid id, ClaimsPrincipal user, [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }

        // Its runs are deleted with it (ON DELETE CASCADE in the database).
        db.Areas.Remove(area);
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    // limit is clamped to 1..50; a value that is not a whole number gets 400.
    private static Task<Results<Ok<RunResponse[]>, NotFound, ValidationProblem>> ListRuns(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromQuery] string? limit = null) =>
        ListRunsAsync(db, id, user.UserId(), limit, deadLettersOnly: false);

    // The same list as ListRuns, reduced to the runs a replay can take.
    private static Task<Results<Ok<RunResponse[]>, NotFound, ValidationProblem>> ListDeadLetters(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromQuery] string? limit = null) =>
        ListRunsAsync(db, id, user.UserId(), limit, deadLettersOnly: true);

    private static async Task<Results<Ok<RunResponse[]>, NotFound, ValidationProblem>> ListRunsAsync(
        AreaDb db,
        Guid id,
        Guid? userId,
        string? limit,
        bool deadLettersOnly)
    {
        // Parsed here, not by the binder: a bad value then gets the same 400 body as the other routes.
        var take = DefaultRunLimit;
        if (limit != null)
        {
            if (!int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requested))
            {
                return ValidationProblems.From("limit", ValidationCodes.InvalidLimit,
                    $"Le paramètre limit doit être un nombre entier, entre 1 et {MaxRunLimit}.",
                    ValidationParams.Of((ValidationParams.Min, 1), (ValidationParams.Max, MaxRunLimit)));
            }
            take = Math.Clamp(requested, 1, MaxRunLimit);
        }

        if (!await db.Areas.AnyAsync(a => a.Id == id && a.UserId == userId))
        {
            return TypedResults.NotFound();
        }

        var runs = await db.Runs
            .AsNoTracking()
            .Where(r => r.AreaId == id && (!deadLettersOnly || r.Status == "dead_letter"))
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync();
        return TypedResults.Ok(await ToResponsesAsync(db, runs));
    }

    // Another user's run, or a run of another automation, gets 404 like an unknown id.
    private static async Task<Results<Ok<RunResponse>, NotFound>> GetRun(
        Guid id,
        Guid runId,
        ClaimsPrincipal user,
        [FromServices] AreaDb db)
    {
        var run = await FindRunAsync(db, id, runId, user.UserId());
        if (run == null)
        {
            return TypedResults.NotFound();
        }
        return TypedResults.Ok((await ToResponsesAsync(db, [run]))[0]);
    }

    // Only a dead letter or a failed run is replayed: a run in any other status is still in the worker's
    // hands or succeeded, and running a succeeded one again could repeat its reactions. The worker then takes it like any queued run.
    private static async Task<Results<Accepted<RunQueuedResponse>, NotFound, ProblemHttpResult>> ReplayRun(
        Guid id,
        Guid runId,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        CancellationToken ct)
    {
        var userId = user.UserId();
        var run = await FindRunAsync(db, id, runId, userId);
        if (run == null)
        {
            return TypedResults.NotFound();
        }

        var definition = await db.Areas.Where(a => a.Id == id).Select(a => a.Definition).SingleAsync(ct);
        if (!await DeadLetter.ReplayAsync(db, runId, definition, DateTimeOffset.UtcNow, ct))
        {
            // Read again: when two replays race, the loser saw dead_letter and the run is queued by now.
            var status = await db.Runs.Where(r => r.Id == runId).Select(r => r.Status).SingleOrDefaultAsync(ct);
            return TypedResults.Problem(
                detail: "Seule une exécution en dead_letter ou en échec peut être rejouée : celle-ci est encore en cours ou a réussi.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = RunNotDeadLetter, ["runStatus"] = status ?? run.Status });
        }

        return TypedResults.Accepted((string?)null, new RunQueuedResponse(runId, "queued"));
    }

    // The run is only queued: the worker executes it like any other queued run.
    private static async Task<Results<Accepted<RunQueuedResponse>, NotFound>> TriggerRun(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var area = await db.Areas
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        var run = new Run
        {
            AreaId = id,
            EventKey = "manual:" + now.ToString("O", CultureInfo.InvariantCulture),
            DefinitionSnapshot = area.Definition,
            TriggerOutput = PollRun.NoOutput,
            Status = "queued",
            // The worker only takes runs whose next_attempt_at has passed.
            NextAttemptAt = now,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();

        return TypedResults.Accepted((string?)null, new RunQueuedResponse(run.Id, run.Status));
    }

    // The binder sees a string (see ListRunsAsync); the document tells clients it is a number.
    private static Task DocumentLimit(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (operation.Parameters?.FirstOrDefault(p => p.Name == "limit") is OpenApiParameter limit)
        {
            limit.Description = $"How many runs to return, from 1 to {MaxRunLimit} (default {DefaultRunLimit}). Values outside the range are clamped.";
            limit.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        }
        return Task.CompletedTask;
    }

    private static Task<Run?> FindRunAsync(AreaDb db, Guid areaId, Guid runId, Guid? userId) =>
        db.Runs
            .AsNoTracking()
            .Where(r => r.Id == runId && r.AreaId == areaId && db.Areas.Any(a => a.Id == areaId && a.UserId == userId))
            .FirstOrDefaultAsync();

    // The runs as the API shows them, each with its steps in the order they started.
    private static async Task<RunResponse[]> ToResponsesAsync(AreaDb db, List<Run> runs)
    {
        var runIds = runs.Select(r => r.Id).ToList();
        var steps = (await db.RunSteps
                .AsNoTracking()
                .Where(s => runIds.Contains(s.RunId))
                .OrderBy(s => s.StartedAt)
                .ToListAsync())
            .ToLookup(s => s.RunId);

        return runs
            .Select(r => new RunResponse(
                r.Id,
                r.Status,
                r.EventKey,
                r.CreatedAt,
                r.NextAttemptAt,
                r.FinishedAt,
                r.ErrorCode,
                steps[r.Id]
                    .Select(s => new RunStepResponse(s.NodeId, s.NodeType, s.Status, s.Attempts, s.ErrorCode, s.ErrorMessage))
                    .ToArray()))
            .ToArray();
    }

    // The rule for a trimmed automation name, shared by POST and PATCH. Null when the name is valid.
    private static ValidationError? CheckName(string name) =>
        name.Length is > 0 and <= 100
            ? null
            : new ValidationError("name", ValidationCodes.NameLength,
                "Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés).",
                ValidationParams.Of((ValidationParams.Min, 1), (ValidationParams.Max, 100)));

    // The rule for the retry setting, shared by POST and PATCH. Null when it is valid or absent.
    private static ValidationError? CheckRetry(int? attempts) =>
        attempts is null or (>= AreaRow.MinRetryAttempts and <= AreaRow.MaxRetryAttempts)
            ? null
            : new ValidationError("retryMaxAttempts", ValidationCodes.OutOfRange,
                string.Format(CultureInfo.InvariantCulture, ValidationMessages.Range,
                    "retryMaxAttempts", AreaRow.MinRetryAttempts, AreaRow.MaxRetryAttempts),
                ValidationParams.Of(
                    (ValidationParams.Field, "retryMaxAttempts"),
                    (ValidationParams.Unit, ValidationParams.Number),
                    (ValidationParams.Min, AreaRow.MinRetryAttempts),
                    (ValidationParams.Max, AreaRow.MaxRetryAttempts)));

    private static AreaResponse WithHookUrl(AreaResponse area, HttpRequest request, IConfiguration configuration) =>
        area with { HookUrl = HookEndpoints.UrlOf(area.Id, request, configuration) };

    // A new automation has not run yet.
    private static AreaResponse ToResponse(AreaRow area) =>
        new(area.Id, area.Name, area.Enabled, area.Definition, area.CreatedAt, area.UpdatedAt, null, null,
            area.RetryMaxAttempts, area.NotifyOnFailure);

    // One automation of this user, with its last run, in one query. Null when it is not theirs.
    private static Task<AreaResponse?> ReadAsync(AreaDb db, Guid id, Guid? userId) =>
        db.Areas
            .AsNoTracking()
            .Where(a => a.Id == id && a.UserId == userId)
            .Select(a => new AreaResponse(
                a.Id,
                a.Name,
                a.Enabled,
                a.Definition,
                a.CreatedAt,
                a.UpdatedAt,
                // Written out here and in List: EF translates the lambda, not a helper called from it.
                db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => r.Status).FirstOrDefault(),
                db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => (DateTimeOffset?)r.CreatedAt).FirstOrDefault(),
                a.RetryMaxAttempts,
                a.NotifyOnFailure,
                null)) // the address depends on the request: WithHookUrl adds it
            .FirstOrDefaultAsync();
}
