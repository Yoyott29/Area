using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateClickUpTaskParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant de la liste ClickUp qui reçoit la tâche")] string ListId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1024, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Nom de la tâche")] string Name,
    [property: DataType(DataType.MultilineText), Description("Description de la tâche")] string? Description = null);

public sealed record ClickUpTaskOutput(
    [property: Description("Identifiant de la tâche")] string Id,
    [property: Description("Nom de la tâche")] string Name,
    [property: Description("Adresse web de la tâche")] string Url);

public sealed class CreateClickUpTaskReaction(IHttpClientFactory f) : ProdReaction<CreateClickUpTaskParams, ClickUpTaskOutput>(f)
{
    public override string Type => "clickup.create_task";
    public override string Description => "Crée une tâche dans une liste ClickUp.";

    protected override async Task<ClickUpTaskOutput> ExecuteAsync(CreateClickUpTaskParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "token", ct);
        // A personal ClickUp token goes in the Authorization header as is, without "Bearer".
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, $"https://api.clickup.com/api/v2/list/{Prod.Q(p.ListId.Trim())}/task",
            new { name = p.Name, description = p.Description ?? "" }, ct, r => r.Headers.TryAddWithoutValidation("Authorization", token), "ClickUp");
        return new ClickUpTaskOutput(json.Str("id"), json.Str("name"), json.Str("url"));
    }
}
