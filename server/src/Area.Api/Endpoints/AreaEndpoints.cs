using System.Security.Claims;
using System.Text.Json;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Core.Registry;
using Area.Core.Workflows;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Endpoints;

// Body of POST /areas (definition = the workflow JSON, see ADR 02).
public sealed record CreateAreaRequest(string Name, JsonElement Definition);

// Body of PATCH /areas/{id}: switch an automation on or off. An absent field is left unchanged.
public sealed record UpdateAreaRequest(bool? Enabled);

// One automation in a list, without its workflow document.
public sealed record AreaSummary(Guid Id, string Name, bool Enabled, string TriggerType, DateTimeOffset UpdatedAt);

// One automation with its full workflow document.
public sealed record AreaResponse(
    Guid Id,
    string Name,
    bool Enabled,
    JsonElement Definition,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public static class AreaEndpoints
{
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
            .WithSummary("Switch an automation on or off.")
            .Produces(StatusCodes.Status401Unauthorized);
        areas.MapDelete("/{id:guid}", Delete)
            .WithName("DeleteArea")
            .WithSummary("Delete an automation.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<Ok<AreaSummary[]>> List(ClaimsPrincipal user, [FromServices] AreaDb db)
    {
        var userId = user.UserId();
        var areas = await db.Areas
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AreaSummary(a.Id, a.Name, a.Enabled, a.TriggerType, a.UpdatedAt))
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
        if (name.Length == 0 || name.Length > 100)
        {
            errors.Add(new ValidationError("name", "The name needs 1 to 100 characters."));
        }
        if (errors.Count > 0)
        {
            // 400 with { "errors": { "definition.trigger.type": ["Unknown node type ..."] } }
            var byField = errors
                .GroupBy(e => e.Path)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
            return TypedResults.ValidationProblem(byField);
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
        var userId = user.UserId();
        var area = await db.Areas.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (area == null)
        {
            return TypedResults.NotFound();
        }
        return TypedResults.Ok(ToResponse(area));
    }

    private static async Task<Results<Ok<AreaResponse>, NotFound>> Update(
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

        // The scheduler skips disabled automations.
        if (body.Enabled is bool enabled)
        {
            area.Enabled = enabled;
        }
        area.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return TypedResults.Ok(ToResponse(area));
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

    private static AreaResponse ToResponse(AreaRow area) =>
        new(area.Id, area.Name, area.Enabled, area.Definition, area.CreatedAt, area.UpdatedAt);
}
