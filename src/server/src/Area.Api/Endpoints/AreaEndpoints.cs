using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Core.Workflows;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

// Body of POST /areas and PUT /areas/{id} (definition = the workflow JSON, see ADR 02).
public sealed record CreateAreaRequest(string Name, JsonElement Definition);

// Body of PATCH /areas/{id}: switch an automation on or off and/or rename it. An absent field is left unchanged.
public sealed record UpdateAreaRequest(bool? Enabled, string? Name);

// One automation in a list, without its workflow document. LastRunStatus and LastRunAt describe the
// most recent run, whatever its status; both are null while the automation has no run.
public sealed record AreaSummary(
    Guid Id,
    string Name,
    bool Enabled,
    string TriggerType,
    DateTimeOffset UpdatedAt,
    string? LastRunStatus,
    DateTimeOffset? LastRunAt,
    DateTimeOffset CreatedAt,
    JsonElement Settings,
    int NodeCount,
    string[] Services);

// One automation with its full workflow document. LastRunStatus and LastRunAt are the same as in the list.
public sealed record AreaResponse(
    Guid Id,
    string Name,
    bool Enabled,
    JsonElement Definition,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? LastRunStatus,
    DateTimeOffset? LastRunAt);

// One node of a run. The error fields are null unless the step failed.
public sealed record RunStepResponse(
    string NodeId,
    string NodeType,
    string Status,
    int Attempts,
    string? ErrorCode,
    string? ErrorMessage,
    JsonElement? Input,
    JsonElement? Output,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt);

// One execution of an automation, newest first in a list.
public sealed record RunResponse(
    Guid Id,
    Guid AreaId,
    string AreaName,
    string Status,
    string EventKey,
    string? Branch,
    string? ErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? FinishedAt,
    JsonElement TriggerOutput,
    RunStepResponse[] Steps);

// Answer of POST /areas/{id}/runs: the run that was queued.
public sealed record RunQueuedResponse(Guid Id, string Status);

public static class AreaEndpoints
{
    private const int DefaultRunLimit = 20;
    private const int MaxRunLimit = 50;

    public static IEndpointRouteBuilder MapAreaEndpoints(this IEndpointRouteBuilder app)
    {
        // Every /areas route needs a logged-in user (401 otherwise).
        var areas = app.MapGroup("/areas").WithTags("Areas").RequireAuthorization();

        areas.MapGet("", List)
            .WithName("ListAreas")
            .WithSummary("The logged-in user's automations.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPost("", Create)
            .WithName("CreateArea")
            .WithSummary("Create an automation from a workflow document.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapGet("/{id:guid}", Get)
            .WithName("GetArea")
            .WithSummary("One automation with its workflow document.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPut("/{id:guid}", Replace)
            .WithName("ReplaceArea")
            .WithSummary("Replace the name and workflow of an automation.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapPatch("/{id:guid}", Update)
            .WithName("UpdateArea")
            .WithSummary("Switch an automation on or off, or rename it.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapDelete("/{id:guid}", Delete)
            .WithName("DeleteArea")
            .WithSummary("Delete an automation.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapGet("/{id:guid}/runs", ListRuns)
            .WithName("ListAreaRuns")
            .WithSummary("The executions of an automation, newest first.")
            .Produces(StatusCodes.Status401Unauthorized)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                // The binder sees a string (see ListRuns); the document tells clients it is a number.
                if (operation.Parameters?.FirstOrDefault(p => p.Name == "limit") is OpenApiParameter limit)
                {
                    limit.Description = $"How many runs to return, from 1 to {MaxRunLimit} (default {DefaultRunLimit}). Values outside the range are clamped.";
                    limit.Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
                }
                return Task.CompletedTask;
            });
        areas.MapPost("/{id:guid}/runs", TriggerRun)
            .WithName("TriggerAreaRun")
            .WithSummary("Queue one execution of an automation now.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<Ok<AreaSummary[]>> List(ClaimsPrincipal user, [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var rows = await db.Areas
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                Area = a,
                // The last run: two subqueries of the same statement, so one round trip and one snapshot.
                // The id breaks a tie on CreatedAt, as in ListRuns.
                LastStatus = db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => r.Status).FirstOrDefault(),
                LastAt = db.Runs.Where(r => r.AreaId == a.Id)
                    .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => (DateTimeOffset?)r.CreatedAt).FirstOrDefault(),
            })
            .ToListAsync();
        var areas = rows.Select(r =>
        {
            var (count, services) = Describe(r.Area.Definition);
            return new AreaSummary(
                r.Area.Id, r.Area.Name, r.Area.Enabled, r.Area.TriggerType, r.Area.UpdatedAt,
                r.LastStatus, r.LastAt, r.Area.CreatedAt, SettingsOf(r.Area.Definition), count, services);
        }).ToArray();
        return TypedResults.Ok(areas);
    }

    // Node count and distinct service ids of a definition, v1 and v2.
    private static (int Count, string[] Services) Describe(JsonElement definition)
    {
        var types = new List<string>();
        if (definition.ValueKind == JsonValueKind.Object)
        {
            if (definition.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
            {
                types.AddRange(nodes.EnumerateArray().Select(TypeOf));
            }
            else
            {
                if (definition.TryGetProperty("trigger", out var trigger))
                {
                    types.Add(TypeOf(trigger));
                }
                if (definition.TryGetProperty("condition", out var condition))
                {
                    types.Add(TypeOf(condition));
                }
                foreach (var list in new[] { "steps", "then", "else" })
                {
                    if (definition.TryGetProperty(list, out var items) && items.ValueKind == JsonValueKind.Array)
                    {
                        types.AddRange(items.EnumerateArray().Select(TypeOf));
                    }
                }
            }
        }
        var services = types
            .Where(t => t.Contains('.'))
            .Select(t => t[..t.IndexOf('.')])
            .Distinct()
            .ToArray();
        return (types.Count, services);
    }

    private static string TypeOf(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("type", out var type)
            && type.ValueKind == JsonValueKind.String ? type.GetString() ?? "" : "";

    private static JsonElement SettingsOf(JsonElement definition) =>
        definition.ValueKind == JsonValueKind.Object && definition.TryGetProperty("settings", out var settings)
            && settings.ValueKind == JsonValueKind.Object
            ? settings.Clone()
            : JsonDocument.Parse("{}").RootElement;

    // The trigger node: v1 definition.trigger, v2 the node with id "trigger". Null when absent.
    private static JsonElement? TriggerNode(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        if (definition.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
        {
            foreach (var node in nodes.EnumerateArray())
            {
                if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty("id", out var id) && id.GetString() == "trigger")
                {
                    return node;
                }
            }
            return null;
        }
        return definition.TryGetProperty("trigger", out var trigger) ? trigger : null;
    }

    private static string? TriggerTypeOf(JsonElement definition) =>
        TriggerNode(definition) is { } node && TypeOf(node) is { Length: > 0 } type ? type : null;

    private static string TriggerParamsJson(JsonElement definition) =>
        TriggerNode(definition) is { } node && node.TryGetProperty("params", out var p) ? p.GetRawText() : "{}";

    // Validates name and definition; returns the errors and the trimmed name.
    private static (List<ValidationError> Errors, string Name, ITriggerNode? Trigger) Check(
        CreateAreaRequest body, WorkflowValidator validator, INodeRegistry registry)
    {
        var errors = validator.Validate(body.Definition);
        var name = body.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 100)
        {
            errors.Add(new ValidationError("name", ValidationCodes.NameLength,
                "Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés)."));
        }
        var trigger = errors.Count == 0 && TriggerTypeOf(body.Definition) is { } type
            ? registry.Find(type) as ITriggerNode
            : null;
        return (errors, name, trigger);
    }

    private static async Task<Results<Created<AreaResponse>, ValidationProblem, UnauthorizedHttpResult>> Create(
        CreateAreaRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] WorkflowValidator validator,
        [FromServices] INodeRegistry registry)
    {
        // The token is valid, but the account may have been deleted since.
        var userId = user.UserId();
        if (userId == null || !await db.Users.AnyAsync(u => u.Id == userId))
        {
            return TypedResults.Unauthorized();
        }

        // 400 with { "errors": { "definition.trigger.type": ["Le type de nœud ..."] },
        //            "codes":  { "definition.trigger.type": ["unknown_node_type"] } }
        var (errors, name, trigger) = Check(body, validator, registry);
        if (errors.Count > 0 || trigger is null)
        {
            return ValidationProblems.From(errors);
        }
        var triggerType = TriggerTypeOf(body.Definition)!;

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
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Areas.Add(area);
        await db.SaveChangesAsync();

        return TypedResults.Created($"/areas/{area.Id}", ToResponse(area));
    }

    // Another user's automation gets 404 (not 403), so nobody can tell that the id exists.
    private static async Task<Results<Ok<AreaResponse>, NotFound>> Get(Guid id, ClaimsPrincipal user, [FromServices] AreaDb db)
    {
        var area = await ReadAsync(db, id, user.UserId());
        if (area == null)
        {
            return TypedResults.NotFound();
        }
        return TypedResults.Ok(area);
    }

    private static async Task<Results<Ok<AreaResponse>, NotFound, ValidationProblem>> Replace(
        Guid id,
        CreateAreaRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromServices] WorkflowValidator validator,
        [FromServices] INodeRegistry registry)
    {
        var userId = user.UserId();
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }

        var (errors, name, trigger) = Check(body, validator, registry);
        if (errors.Count > 0 || trigger is null)
        {
            return ValidationProblems.From(errors);
        }
        var triggerType = TriggerTypeOf(body.Definition)!;

        // A changed trigger (type or params) invalidates what the last poll remembered.
        var triggerChanged = area.TriggerType != triggerType
            || TriggerParamsJson(area.Definition) != TriggerParamsJson(body.Definition);

        var now = DateTimeOffset.UtcNow;
        area.Name = name;
        area.Definition = body.Definition.Clone();
        area.DefinitionVersion++;
        area.TriggerType = triggerType;
        area.PollIntervalSeconds = Math.Max(60, (int)trigger.DefaultPollInterval.TotalSeconds);
        area.NextPollAt = now;
        if (triggerChanged)
        {
            area.TriggerState = JsonDocument.Parse("{}").RootElement;
        }
        area.UpdatedAt = now;
        await db.SaveChangesAsync();
        return TypedResults.Ok((await ReadAsync(db, id, userId))!);
    }

    private static async Task<Results<Ok<AreaResponse>, NotFound, ValidationProblem>> Update(
        Guid id,
        UpdateAreaRequest body,
        ClaimsPrincipal user,
        [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }

        if (body.Name is not null)
        {
            var name = body.Name.Trim();
            if (name.Length == 0 || name.Length > 100)
            {
                return ValidationProblems.From("name", ValidationCodes.NameLength,
                    "Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés).");
            }
            area.Name = name;
        }
        // The scheduler skips disabled automations; an enabled one is polled at once.
        if (body.Enabled is bool enabled)
        {
            if (enabled && !area.Enabled)
            {
                area.NextPollAt = DateTimeOffset.UtcNow;
            }
            area.Enabled = enabled;
        }
        area.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();

        // Read back with the last run, so PATCH says the same as GET.
        return TypedResults.Ok((await ReadAsync(db, id, userId))!);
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
    private static async Task<Results<Ok<RunResponse[]>, NotFound, ValidationProblem>> ListRuns(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromQuery] string? limit = null)
    {
        // Parsed here, not by the binder: a bad value then gets the same 400 body as the other routes.
        var take = DefaultRunLimit;
        if (limit != null)
        {
            if (!int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requested))
            {
                return ValidationProblems.From("limit", ValidationCodes.InvalidLimit,
                    $"Le paramètre limit doit être un nombre entier, entre 1 et {MaxRunLimit}.");
            }
            take = Math.Clamp(requested, 1, MaxRunLimit);
        }

        var userId = user.UserId();
        if (!await db.Areas.AnyAsync(a => a.Id == id && a.UserId == userId))
        {
            return TypedResults.NotFound();
        }

        var query = db.Runs.AsNoTracking().Where(r => r.AreaId == id);
        return TypedResults.Ok(await ReadRunsAsync(db, query, take));
    }

    // GET /runs: the runs of all the user's areas, newest first. limit 1..200, optional status filter.
    internal static async Task<Results<Ok<RunResponse[]>, ValidationProblem, UnauthorizedHttpResult>> ListAllRuns(
        ClaimsPrincipal user,
        [FromServices] AreaDb db,
        [FromQuery] string? limit = null,
        [FromQuery] string? status = null)
    {
        var take = 50;
        if (limit != null)
        {
            if (!int.TryParse(limit, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requested))
            {
                return ValidationProblems.From("limit", ValidationCodes.InvalidLimit,
                    "Le paramètre limit doit être un nombre entier, entre 1 et 200.");
            }
            take = Math.Clamp(requested, 1, 200);
        }
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var query = db.Runs.AsNoTracking()
            .Where(r => db.Areas.Any(a => a.Id == r.AreaId && a.UserId == userId));
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(r => r.Status == status);
        }
        return TypedResults.Ok(await ReadRunsAsync(db, query, take));
    }

    private static async Task<RunResponse[]> ReadRunsAsync(AreaDb db, IQueryable<Run> query, int take)
    {
        var runs = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync();
        var runIds = runs.Select(r => r.Id).ToList();
        var areaIds = runs.Select(r => r.AreaId).Distinct().ToList();
        var names = await db.Areas.AsNoTracking()
            .Where(a => areaIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Name);
        var steps = (await db.RunSteps
                .AsNoTracking()
                .Where(s => runIds.Contains(s.RunId))
                .OrderBy(s => s.StartedAt)
                .ToListAsync())
            .ToLookup(s => s.RunId);

        return runs
            .Select(r => new RunResponse(
                r.Id,
                r.AreaId,
                names.GetValueOrDefault(r.AreaId, ""),
                r.Status,
                r.EventKey,
                r.Branch,
                r.ErrorCode,
                r.CreatedAt,
                r.NextAttemptAt,
                r.FinishedAt,
                r.TriggerOutput,
                steps[r.Id]
                    .Select(s => new RunStepResponse(s.NodeId, s.NodeType, s.Status, s.Attempts, s.ErrorCode,
                        s.ErrorMessage, s.Input, s.Output, s.StartedAt, s.FinishedAt))
                    .ToArray()))
            .ToArray();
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

    // A new automation has not run yet.
    private static AreaResponse ToResponse(AreaRow area) =>
        new(area.Id, area.Name, area.Enabled, area.Definition, area.CreatedAt, area.UpdatedAt, null, null);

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
                    .Select(r => (DateTimeOffset?)r.CreatedAt).FirstOrDefault()))
            .FirstOrDefaultAsync();
}
