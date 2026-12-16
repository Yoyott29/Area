using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateJiraIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Display(Prompt = "PROJ"),
        Description("Clé du projet Jira")] string ProjectKey,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Résumé (titre) du ticket")] string Summary,
    [property: DataType(DataType.MultilineText), Description("Description du ticket")] string? Description = null,
    [property: DefaultValue("Task"), Description("Type de ticket : Task, Bug, Story...")] string IssueType = "Task");

public sealed record NewJiraIssueParams(
    [property: Display(Prompt = "PROJ"), Description("Clé du projet à surveiller (ignorée si une requête JQL est indiquée)")] string? ProjectKey = null,
    [property: Display(Prompt = "project = PROJ AND priority = High ORDER BY created DESC"),
        Description("Requête JQL personnalisée (facultatif, remplace la clé de projet)")] string? Jql = null);

public sealed record JiraIssueOutput(
    [property: Description("Clé du ticket, par exemple PROJ-42")] string Key,
    [property: Description("Résumé (titre) du ticket")] string Summary,
    [property: Description("Statut du ticket")] string Status,
    [property: Description("Adresse web du ticket")] string Url);

internal static class JiraApi
{
    public static async Task<(string Site, Action<HttpRequestMessage> Auth)> AuthAsync(IConnectionAccessor c, CancellationToken ct)
    {
        var site = Prod.Slug(await Credentials.ReadAsync(c, "site", ct));
        var basic = Prod.Basic(await Credentials.ReadAsync(c, "email", ct), await Credentials.ReadAsync(c, "api_token", ct));
        return (site, r => r.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic));
    }
}

public sealed class CreateJiraIssueReaction(IHttpClientFactory f) : ProdReaction<CreateJiraIssueParams, JiraIssueOutput>(f)
{
    public override string Type => "jira.create_issue";
    public override string Description => "Crée un ticket dans un projet Jira.";

    protected override async Task<JiraIssueOutput> ExecuteAsync(CreateJiraIssueParams p, ReactionContext ctx, CancellationToken ct)
    {
        var (site, auth) = await JiraApi.AuthAsync(ctx.Connection, ct);
        var fields = new Dictionary<string, object>
        {
            ["project"] = new { key = p.ProjectKey.Trim() },
            ["summary"] = p.Summary,
            ["issuetype"] = new { name = string.IsNullOrWhiteSpace(p.IssueType) ? "Task" : p.IssueType.Trim() },
        };
        if (!string.IsNullOrWhiteSpace(p.Description))
        {
            // The v3 API wants Atlassian Document Format, not plain text.
            fields["description"] = new
            {
                type = "doc",
                version = 1,
                content = new[] { new { type = "paragraph", content = new[] { new { type = "text", text = p.Description } } } },
            };
        }
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, $"https://{site}/rest/api/3/issue", new { fields }, ct, auth, "Jira");
        return new JiraIssueOutput(json.Str("key"), p.Summary, "", $"https://{site}/browse/{json.Str("key")}");
    }
}

public sealed class NewJiraIssueTrigger(IHttpClientFactory f) : ProdTrigger<NewJiraIssueParams, JiraIssueOutput>(f)
{
    public override string Type => "jira.new_issue";
    public override string Description => "Se déclenche quand un ticket Jira est créé (projet ou requête JQL).";

    protected override async Task<PollResult> PollAsync(NewJiraIssueParams p, TriggerContext ctx, CancellationToken ct)
    {
        var jql = !string.IsNullOrWhiteSpace(p.Jql) ? p.Jql.Trim()
            : !string.IsNullOrWhiteSpace(p.ProjectKey) ? $"project = \"{p.ProjectKey.Trim().Replace("\"", "")}\" ORDER BY created DESC"
            : throw new PermanentNodeException("invalid_params", "Provide a project_key or a jql query.");
        var (site, auth) = await JiraApi.AuthAsync(ctx.Connection, ct);
        var url = $"https://{site}/rest/api/3/search/jql?jql={Prod.Q(jql)}&maxResults=10&fields=summary,status";
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, auth, "Jira");
        return NewItems(ctx, Prod.Items(json.Prop("issues")).Select(i => Ev("issue:" + i.Str("id"),
            new JiraIssueOutput(i.Str("key"), i.Prop("fields").Str("summary"), i.Prop("fields").Prop("status").Str("name"), $"https://{site}/browse/{i.Str("key")}"))));
    }
}
