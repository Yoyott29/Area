using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateGoogleTaskParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1024, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de la tâche")] string Title,
    [property: DataType(DataType.MultilineText), Description("Notes de la tâche")] string? Notes = null,
    [property: Display(Prompt = "2026-12-24"), Description("Échéance : date ISO 8601, ou durée relative comme « in 2 days »")] string? Due = null,
    [property: DefaultValue("@default"), Description("Identifiant de la liste de tâches (@default pour la liste principale)")] string TaskList = "@default");

public sealed record GoogleTaskOutput(
    [property: Description("Identifiant de la tâche")] string Id,
    [property: Description("Titre de la tâche")] string Title,
    [property: Description("Notes de la tâche")] string Notes,
    [property: Description("Date de fin, au format ISO 8601 (vide si non terminée)")] string CompletedAt,
    [property: Description("Adresse web de la tâche")] string Url);

public sealed record TaskCompletedParams(
    [property: DefaultValue("@default"), Description("Identifiant de la liste de tâches (@default pour la liste principale)")] string TaskList = "@default");

internal static class TasksApi
{
    public static string List(string list) =>
        $"https://tasks.googleapis.com/tasks/v1/lists/{Prod.Q(string.IsNullOrWhiteSpace(list) ? "@default" : list.Trim())}/tasks";
}

public sealed class CreateGoogleTaskReaction(IHttpClientFactory f) : ProdReaction<CreateGoogleTaskParams, GoogleTaskOutput>(f)
{
    public override string Type => "google_tasks.create_task";
    public override string Description => "Crée une tâche dans Google Tasks.";

    protected override async Task<GoogleTaskOutput> ExecuteAsync(CreateGoogleTaskParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var body = new Dictionary<string, object?> { ["title"] = p.Title, ["notes"] = p.Notes ?? "" };
        if (!string.IsNullOrWhiteSpace(p.Due))
        {
            // Google Tasks only keeps the date part of "due"; it must be RFC 3339.
            body["due"] = Prod.Iso(new DateTimeOffset(Prod.ParseWhen(p.Due, DateTimeOffset.UtcNow, "due").UtcDateTime.Date, TimeSpan.Zero));
        }
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, TasksApi.List(p.TaskList), body, ct, ConnectorHttp.Bearer(token), "Google Tasks");
        return new GoogleTaskOutput(json.Str("id"), json.Str("title"), json.Str("notes"), "", json.Str("webViewLink"));
    }
}

public sealed class TaskCompletedTrigger(IHttpClientFactory f) : ProdTrigger<TaskCompletedParams, GoogleTaskOutput>(f)
{
    public override string Type => "google_tasks.task_completed";
    public override string Description => "Se déclenche quand une tâche Google Tasks est terminée.";

    protected override async Task<PollResult> PollAsync(TaskCompletedParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var url = TasksApi.List(p.TaskList) + $"?showCompleted=true&showHidden=true&maxResults=100&completedMin={Prod.Q(Prod.Iso(DateTimeOffset.UtcNow.AddDays(-7)))}";
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, ConnectorHttp.Bearer(token), "Google Tasks");
        var done = Prod.Items(json.Prop("items")).Where(t => t.Str("status") == "completed")
            .OrderByDescending(t => t.Str("completed"), StringComparer.Ordinal).Take(10);
        return NewItems(ctx, done.Select(t => Ev($"task:{t.Str("id")}:{t.Str("completed")}",
            new GoogleTaskOutput(t.Str("id"), t.Str("title"), t.Str("notes"), t.Str("completed"), t.Str("webViewLink")))));
    }
}
