using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateTodoistTaskParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(500, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de la tâche")] string Content,
    [property: DataType(DataType.MultilineText), Description("Description de la tâche")] string? Description = null,
    [property: Display(Prompt = "demain à 9h"), Description("Échéance en langage naturel, par exemple « demain à 9h » ou « every monday »")] string? DueString = null,
    [property: Range(1, 4, ErrorMessage = ValidationMessages.Range), DefaultValue(1),
        Description("Priorité de 1 (normale) à 4 (urgente)")] int Priority = 1);

public sealed record TodoistTaskOutput(
    [property: Description("Identifiant de la tâche")] string Id,
    [property: Description("Titre de la tâche")] string Content,
    [property: Description("Description de la tâche")] string Description,
    [property: Description("Adresse web de la tâche")] string Url);

public sealed record NoParams;

internal static class TodoistApi
{
    public const string Base = "https://api.todoist.com/api/v1";

    public static async Task<Action<HttpRequestMessage>> AuthAsync(IConnectionAccessor c, CancellationToken ct) =>
        ConnectorHttp.Bearer(await Credentials.ReadAsync(c, "token", ct));

    public static TodoistTaskOutput ToOutput(JsonElement t) => new(
        t.Str("id") is { Length: > 0 } id ? id : t.Str("task_id"), t.Str("content"), t.Str("description"),
        "https://app.todoist.com/app/task/" + (t.Str("id") is { Length: > 0 } i2 ? i2 : t.Str("task_id")));
}

public sealed class CreateTodoistTaskReaction(IHttpClientFactory f) : ProdReaction<CreateTodoistTaskParams, TodoistTaskOutput>(f)
{
    public override string Type => "todoist.create_task";
    public override string Description => "Crée une tâche dans Todoist.";

    protected override async Task<TodoistTaskOutput> ExecuteAsync(CreateTodoistTaskParams p, ReactionContext ctx, CancellationToken ct)
    {
        var body = new Dictionary<string, object> { ["content"] = p.Content, ["priority"] = p.Priority };
        if (!string.IsNullOrWhiteSpace(p.Description)) { body["description"] = p.Description; }
        if (!string.IsNullOrWhiteSpace(p.DueString)) { body["due_string"] = p.DueString; }
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, TodoistApi.Base + "/tasks", body, ct, await TodoistApi.AuthAsync(ctx.Connection, ct), "Todoist");
        return TodoistApi.ToOutput(json);
    }
}

public sealed class NewTodoistTaskTrigger(IHttpClientFactory f) : ProdTrigger<NoParams, TodoistTaskOutput>(f)
{
    public override string Type => "todoist.new_task";
    public override string Description => "Se déclenche quand une tâche est ajoutée dans Todoist.";

    protected override async Task<PollResult> PollAsync(NoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(Http, TodoistApi.Base + "/tasks?limit=200", ct, await TodoistApi.AuthAsync(ctx.Connection, ct), "Todoist");
        var newest = Prod.Items(json.Prop("results")).OrderByDescending(t => t.Str("added_at"), StringComparer.Ordinal).Take(10);
        return NewItems(ctx, newest.Select(t => Ev("task:" + t.Str("id"), TodoistApi.ToOutput(t))));
    }
}

public sealed class TodoistTaskCompletedTrigger(IHttpClientFactory f) : ProdTrigger<NoParams, TodoistTaskOutput>(f)
{
    public override string Type => "todoist.task_completed";
    public override string Description => "Se déclenche quand une tâche Todoist est terminée.";

    protected override async Task<PollResult> PollAsync(NoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var url = $"{TodoistApi.Base}/tasks/completed/by_completion_date?since={Prod.Q(Prod.Iso(now.AddDays(-7)))}&until={Prod.Q(Prod.Iso(now.AddMinutes(1)))}&limit=50";
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, await TodoistApi.AuthAsync(ctx.Connection, ct), "Todoist");
        var newest = Prod.Items(json.Prop("items")).OrderByDescending(t => t.Str("completed_at"), StringComparer.Ordinal).Take(10);
        return NewItems(ctx, newest.Select(t => Ev($"done:{TodoistApi.ToOutput(t).Id}:{t.Str("completed_at")}", TodoistApi.ToOutput(t))));
    }
}
