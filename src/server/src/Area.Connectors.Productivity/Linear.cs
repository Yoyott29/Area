using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateLinearIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Display(Prompt = "ENG"),
        Description("Clé de l'équipe Linear (par exemple ENG) ou son identifiant")] string Team,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de l'issue")] string Title,
    [property: DataType(DataType.MultilineText), Description("Description de l'issue, au format markdown")] string? Description = null);

public sealed record NewLinearIssueParams(
    [property: Display(Prompt = "ENG"), Description("Clé ou identifiant de l'équipe (toutes les équipes si vide)")] string? Team = null);

public sealed record LinearIssueOutput(
    [property: Description("Identifiant de l'issue, par exemple ENG-42")] string Identifier,
    [property: Description("Titre de l'issue")] string Title,
    [property: Description("Description de l'issue")] string Description,
    [property: Description("Adresse web de l'issue")] string Url);

internal static class LinearApi
{
    private static readonly Regex Uuid = new("^[0-9a-fA-F]{8}-([0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}$");

    public static bool IsId(string team) => Uuid.IsMatch(team.Trim());

    public static async Task<JsonElement> QueryAsync(HttpClient http, IConnectionAccessor c, string query, object variables, CancellationToken ct)
    {
        var key = await Credentials.ReadAsync(c, "api_key", ct);
        var json = await ConnectorHttp.SendJsonAsync(http, HttpMethod.Post, "https://api.linear.app/graphql", new { query, variables }, ct,
            r => r.Headers.TryAddWithoutValidation("Authorization", key), "Linear");
        if (json.Prop("errors").ValueKind == JsonValueKind.Array && json.GetProperty("errors").GetArrayLength() > 0)
        {
            throw new PermanentNodeException("linear_error", "Linear rejected the request: " + json.GetProperty("errors")[0].Str("message"));
        }
        return json.Prop("data");
    }

    public static LinearIssueOutput ToOutput(JsonElement i) => new(i.Str("identifier"), i.Str("title"), i.Str("description"), i.Str("url"));
}

public sealed class CreateLinearIssueReaction(IHttpClientFactory f) : ProdReaction<CreateLinearIssueParams, LinearIssueOutput>(f)
{
    public override string Type => "linear.create_issue";
    public override string Description => "Crée une issue dans Linear.";

    protected override async Task<LinearIssueOutput> ExecuteAsync(CreateLinearIssueParams p, ReactionContext ctx, CancellationToken ct)
    {
        var teamId = p.Team.Trim();
        if (!LinearApi.IsId(teamId))
        {
            var data = await LinearApi.QueryAsync(Http, ctx.Connection,
                "query($key: String!) { teams(filter: { key: { eq: $key } }) { nodes { id } } }", new { key = teamId }, ct);
            teamId = Prod.Items(data.Prop("teams").Prop("nodes")).Select(n => n.Str("id")).FirstOrDefault()
                ?? throw new PermanentNodeException("not_found", $"No Linear team has the key '{teamId}'.");
        }
        var result = await LinearApi.QueryAsync(Http, ctx.Connection,
            "mutation($input: IssueCreateInput!) { issueCreate(input: $input) { success issue { identifier title description url } } }",
            new { input = new { teamId, title = p.Title, description = p.Description ?? "" } }, ct);
        var issue = result.Prop("issueCreate").Prop("issue");
        if (issue.ValueKind != JsonValueKind.Object)
        {
            throw new PermanentNodeException("linear_error", "Linear did not create the issue.");
        }
        return LinearApi.ToOutput(issue);
    }
}

public sealed class NewLinearIssueTrigger(IHttpClientFactory f) : ProdTrigger<NewLinearIssueParams, LinearIssueOutput>(f)
{
    public override string Type => "linear.new_issue";
    public override string Description => "Se déclenche quand une issue est créée dans Linear.";

    protected override async Task<PollResult> PollAsync(NewLinearIssueParams p, TriggerContext ctx, CancellationToken ct)
    {
        var team = p.Team?.Trim() ?? "";
        var filter = team == "" ? new Dictionary<string, object>()
            : new Dictionary<string, object> { ["team"] = LinearApi.IsId(team) ? new { id = new { eq = team } } : new { key = new { eq = team } } };
        var data = await LinearApi.QueryAsync(Http, ctx.Connection,
            "query($filter: IssueFilter) { issues(first: 10, orderBy: createdAt, filter: $filter) { nodes { id identifier title description url } } }",
            new { filter }, ct);
        return NewItems(ctx, Prod.Items(data.Prop("issues").Prop("nodes")).Select(i => Ev("issue:" + i.Str("id"), LinearApi.ToOutput(i))));
    }
}
