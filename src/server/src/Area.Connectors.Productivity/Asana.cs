using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateAsanaTaskParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1024, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Nom de la tâche")] string Name,
    [property: DataType(DataType.MultilineText), Description("Notes de la tâche")] string? Notes = null,
    [property: Description("Identifiant (gid) du projet qui reçoit la tâche")] string? ProjectGid = null,
    [property: Description("Identifiant (gid) de l'espace de travail, si aucun projet n'est indiqué")] string? WorkspaceGid = null);

public sealed record AsanaTaskOutput(
    [property: Description("Identifiant (gid) de la tâche")] string Gid,
    [property: Description("Nom de la tâche")] string Name,
    [property: Description("Adresse web de la tâche")] string Url);

public sealed class CreateAsanaTaskReaction(IHttpClientFactory f) : ProdReaction<CreateAsanaTaskParams, AsanaTaskOutput>(f)
{
    public override string Type => "asana.create_task";
    public override string Description => "Crée une tâche dans Asana.";

    protected override async Task<AsanaTaskOutput> ExecuteAsync(CreateAsanaTaskParams p, ReactionContext ctx, CancellationToken ct)
    {
        var data = new Dictionary<string, object> { ["name"] = p.Name, ["notes"] = p.Notes ?? "" };
        if (!string.IsNullOrWhiteSpace(p.ProjectGid)) { data["projects"] = new[] { p.ProjectGid.Trim() }; }
        else if (!string.IsNullOrWhiteSpace(p.WorkspaceGid)) { data["workspace"] = p.WorkspaceGid.Trim(); }
        else { throw new PermanentNodeException("invalid_params", "Provide a project_gid or a workspace_gid."); }

        var token = await Credentials.ReadAsync(ctx.Connection, "token", ct);
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, "https://app.asana.com/api/1.0/tasks?opt_fields=gid,name,permalink_url",
            new { data }, ct, ConnectorHttp.Bearer(token), "Asana");
        var task = json.Prop("data");
        return new AsanaTaskOutput(task.Str("gid"), task.Str("name"), task.Str("permalink_url"));
    }
}
