using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Area.Api.Endpoints;

// Body of POST /areas (definition = the workflow JSON, see ADR 02).
public sealed record CreateAreaRequest(string Name, JsonElement Definition);

// Body of PATCH /areas/{id}: switch an automation on or off.
public sealed record UpdateAreaRequest(bool Enabled);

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
        var areas = app.MapGroup("/areas").WithTags("Areas");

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

    // Placeholder: fake Defense 2 workflow returned by the stubs.
    private static readonly JsonElement SampleDefinition = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "github.new_issue", "params": { "repository": "area-team/area-demo" } },
          "steps": [ { "id": "notify", "type": "discord.send_webhook_message",
                       "params": { "webhook_url": "https://discord.com/api/webhooks/placeholder", "content": "New issue: {{ trigger.title }}" } } ],
          "condition": { "id": "urgent", "type": "core.condition",
                         "params": { "left": "{{ trigger.title }}", "operator": "contains", "right": "urgent" } },
          "then": [ { "id": "push", "type": "ntfy.send_notification",
                      "params": { "topic": "area-demo", "message": "Urgent issue: {{ trigger.title }}" } } ],
          "else": []
        }
        """).RootElement.Clone();

    private static AreaResponse SampleArea(Guid id, string name, bool enabled, JsonElement definition) =>
        new(id, name, enabled, definition, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    // Placeholder: always returns one fake automation.
    private static Ok<AreaSummary[]> List() =>
        TypedResults.Ok(new[] { new AreaSummary(Guid.Empty, "New issue to Discord", true, "github.new_issue", DateTimeOffset.UtcNow) });

    // Placeholder: returns the automation with a new id, saves nothing.
    private static Results<Created<AreaResponse>, ValidationProblem> Create(CreateAreaRequest body)
    {
        var area = SampleArea(Guid.NewGuid(), body.Name, true, body.Definition);
        return TypedResults.Created($"/areas/{area.Id}", area);
    }

    // Placeholder: any id returns the sample automation.
    private static Results<Ok<AreaResponse>, NotFound> Get(Guid id) =>
        TypedResults.Ok(SampleArea(id, "New issue to Discord", true, SampleDefinition));

    // Placeholder: returns the sample with the new on/off state, saves nothing.
    private static Results<Ok<AreaResponse>, NotFound> Update(Guid id, UpdateAreaRequest body) =>
        TypedResults.Ok(SampleArea(id, "New issue to Discord", body.Enabled, SampleDefinition));

    // Placeholder: deletes nothing.
    private static Results<NoContent, NotFound> Delete(Guid id) =>
        TypedResults.NoContent();
}
