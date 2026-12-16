using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

internal static class GitLabApi
{
    public const string ProjectPattern = @"^[\w.-]+(/[\w.-]+)+$";
    public const string ProjectMessage = "Le champ {0} doit être un chemin de projet GitLab, par exemple gitlab-org/gitlab-runner.";

    /// <summary>The user's token when a connection exists, null otherwise (public projects work anonymously).</summary>
    public static async Task<string?> OptionalTokenAsync(IConnectionAccessor connection, CancellationToken ct)
    {
        try
        {
            return await Credentials.ReadAsync(connection, "token", ct);
        }
        catch (PermanentNodeException)
        {
            return null;
        }
    }

    public static Action<HttpRequestMessage> Auth(string? token) =>
        r => { if (token is not null) { r.Headers.Add("PRIVATE-TOKEN", token); } };

    public static string ProjectUrl(string project) => "https://gitlab.com/api/v4/projects/" + Uri.EscapeDataString(project);
}

// ---- new_issue ----

public sealed record GitLabProjectParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitLabApi.ProjectPattern, ErrorMessage = GitLabApi.ProjectMessage),
        Display(Prompt = "groupe/projet"),
        Description("Chemin du projet GitLab, au format groupe/projet")] string Project);

public sealed record GitLabNewIssueOutput(
    [property: Description("Numéro de l'issue dans le projet")] int Number,
    [property: Description("Titre de l'issue")] string Title,
    [property: Description("Adresse de l'issue")] string Url,
    [property: Description("Identifiant de l'utilisateur qui a ouvert l'issue")] string Author,
    [property: Description("Étiquettes de l'issue")] IReadOnlyList<string> Labels,
    [property: Description("Date de création (ISO 8601)")] string PublishedAt,
    [property: Description("Description de l'issue, sans balises")] string Summary);

public sealed class GitLabNewIssueTrigger(IHttpClientFactory httpClients) : Trigger<GitLabProjectParams, GitLabNewIssueOutput>
{
    public override string Type => "gitlab.new_issue";
    public override string Description => "Se déclenche quand une issue est ouverte dans un projet GitLab.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(2);

    protected override async Task<PollResult> PollAsync(GitLabProjectParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await GitLabApi.OptionalTokenAsync(ctx.Connection, ct);
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            GitLabApi.ProjectUrl(p.Project) + "/issues?order_by=created_at&sort=desc&per_page=10&state=opened", ct, GitLabApi.Auth(token), "GitLab");
        if (json.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return Feed.Result([]);
        }
        return Feed.Result(json.EnumerateArray().Select(i => Event("gitlab:issue:" + i.Str("id"), new GitLabNewIssueOutput(
            (int)i.Num("iid"), Feed.Clean(i.Str("title"), 500), i.Str("web_url"), Feed.Obj(i, "author").Str("username"),
            Feed.Strings(i, "labels"), Feed.Date(i.Str("created_at")), Feed.Clean(i.Str("description"))))));
    }
}

// ---- new_release ----

public sealed record GitLabNewReleaseOutput(
    [property: Description("Étiquette Git (tag) de la version")] string Tag,
    [property: Description("Nom de la version")] string Name,
    [property: Description("Adresse de la version")] string Url,
    [property: Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: Description("Notes de version, sans balises")] string Summary);

public sealed class GitLabNewReleaseTrigger(IHttpClientFactory httpClients) : Trigger<GitLabProjectParams, GitLabNewReleaseOutput>
{
    public override string Type => "gitlab.new_release";
    public override string Description => "Se déclenche quand une version est publiée dans un projet GitLab.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(GitLabProjectParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await GitLabApi.OptionalTokenAsync(ctx.Connection, ct);
        var json = await ConnectorHttp.GetJsonAsync(Feed.Client(httpClients),
            GitLabApi.ProjectUrl(p.Project) + "/releases?per_page=10", ct, GitLabApi.Auth(token), "GitLab");
        if (json.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return Feed.Result([]);
        }
        return Feed.Result(json.EnumerateArray().Select(r => Event($"gitlab:release:{p.Project}:{r.Str("tag_name")}", new GitLabNewReleaseOutput(
            r.Str("tag_name"), Feed.Clean(r.Str("name"), 300),
            $"https://gitlab.com/{p.Project}/-/releases/{Uri.EscapeDataString(r.Str("tag_name"))}",
            Feed.Date(r.Str("released_at") is { Length: > 0 } at ? at : r.Str("created_at")), Feed.Clean(r.Str("description"))))));
    }
}

// ---- create_issue ----

public sealed record GitLabCreateIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitLabApi.ProjectPattern, ErrorMessage = GitLabApi.ProjectMessage),
        Display(Prompt = "groupe/projet"),
        Description("Chemin du projet GitLab, au format groupe/projet")] string Project,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de l'issue")] string Title,
    [property: StringLength(100000, ErrorMessage = ValidationMessages.MaxLength),
        DataType(DataType.MultilineText),
        Description("Description de l'issue (Markdown)")] string? Description = null,
    [property: StringLength(500, ErrorMessage = ValidationMessages.MaxLength),
        Display(Prompt = "bug, urgent"),
        Description("Étiquettes séparées par des virgules")] string? Labels = null);

public sealed record GitLabCreateIssueOutput(
    [property: Description("Numéro de l'issue créée")] int Number,
    [property: Description("Titre de l'issue créée")] string Title,
    [property: Description("Adresse de l'issue créée")] string Url);

public sealed class GitLabCreateIssueReaction(IHttpClientFactory httpClients) : Reaction<GitLabCreateIssueParams, GitLabCreateIssueOutput>
{
    public override string Type => "gitlab.create_issue";
    public override string Description => "Crée une issue dans un projet GitLab.";

    protected override async Task<GitLabCreateIssueOutput> ExecuteAsync(GitLabCreateIssueParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "token", ct);
        var body = new Dictionary<string, string> { ["title"] = p.Title };
        if (!string.IsNullOrWhiteSpace(p.Description)) { body["description"] = p.Description; }
        if (!string.IsNullOrWhiteSpace(p.Labels)) { body["labels"] = p.Labels; }
        var json = await ConnectorHttp.SendJsonAsync(Feed.Client(httpClients), HttpMethod.Post,
            GitLabApi.ProjectUrl(p.Project) + "/issues", body, ct, GitLabApi.Auth(token), "GitLab");
        return new GitLabCreateIssueOutput((int)json.Num("iid"), json.Str("title"), json.Str("web_url"));
    }
}
