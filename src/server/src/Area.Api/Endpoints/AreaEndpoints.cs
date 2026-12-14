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

// Body of POST /areas (definition = the workflow JSON, see ADR 02).
public sealed record CreateAreaRequest(string Name, JsonElement Definition);

// Body of PATCH /areas/{id}: update any supplied automation fields; absent fields are left unchanged.
public sealed record UpdateAreaRequest(bool? Enabled = null, string? Name = null, JsonElement? Definition = null);

// One automation in a list, without its workflow document. LastRunStatus and LastRunAt describe the
// most recent run, whatever its status; both are null while the automation has no run.
public sealed record AreaSummary(
    Guid Id,
    string Name,
    bool Enabled,
    string TriggerType,
    DateTimeOffset UpdatedAt,
    string? LastRunStatus,
    DateTimeOffset? LastRunAt);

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
    string? ErrorMessage);

// One execution of an automation, newest first in a list.
public sealed record RunResponse(
    Guid Id,
    string Status,
    string EventKey,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? FinishedAt,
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
        areas.MapPatch("/{id:guid}", Update)
            .WithName("UpdateArea")
            .WithSummary("Update an automation's name, workflow, or enabled state.")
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
        [FromServices] INodeRegistry registry)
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

    private static async Task<Results<Ok<AreaResponse>, NotFound, ValidationProblem>> Update(
        Guid id,
        UpdateAreaRequest body,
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

        var runs = await db.Runs
            .AsNoTracking()
            .Where(r => r.AreaId == id)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .ToListAsync();
        var runIds = runs.Select(r => r.Id).ToList();
        var steps = (await db.RunSteps
                .AsNoTracking()
                .Where(s => runIds.Contains(s.RunId))
                .OrderBy(s => s.StartedAt)
                .ToListAsync())
            .ToLookup(s => s.RunId);

        var body = runs
            .Select(r => new RunResponse(
                r.Id,
                r.Status,
                r.EventKey,
                r.CreatedAt,
                r.NextAttemptAt,
                r.FinishedAt,
                steps[r.Id]
                    .Select(s => new RunStepResponse(s.NodeId, s.NodeType, s.Status, s.Attempts, s.ErrorCode, s.ErrorMessage))
                    .ToArray()))
            .ToArray();
        return TypedResults.Ok(body);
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

    // The rule for a trimmed automation name, shared by POST and PATCH. Null when the name is valid.
    private static ValidationError? CheckName(string name) =>
        name.Length is > 0 and <= 100
            ? null
            : new ValidationError("name", ValidationCodes.NameLength,
                "Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés).");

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
