using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

public sealed record CreateIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(256, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de l'issue")] string Title,
    [property: DataType(DataType.MultilineText), StringLength(65536, ErrorMessage = ValidationMessages.MaxLength),
        Description("Description de l'issue, au format markdown")] string? Body = null,
    [property: StringLength(1000, ErrorMessage = ValidationMessages.MaxLength),
        Display(Prompt = "bug, urgent"),
        Description("Étiquettes à ajouter, séparées par des virgules")] string? Labels = null);

public sealed record IssueRefOutput(
    [property: Description("Numéro de l'issue")] int Number,
    [property: Description("Adresse web de l'issue")] string Url);

public sealed record AddLabelParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range),
        Description("Numéro de l'issue ou de la pull request")] int IssueNumber,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Display(Prompt = "bug, urgent"),
        Description("Étiquettes à ajouter, séparées par des virgules")] string Labels);

public sealed record AddLabelOutput(
    [property: Description("Toutes les étiquettes de l'issue après l'ajout, séparées par des virgules")] string Labels);

public sealed record CloseIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range),
        Description("Numéro de l'issue à fermer")] int IssueNumber,
    [property: AllowedValues("completed", "not_planned"), DefaultValue("completed"),
        Description("Raison de la fermeture : completed (terminée) ou not_planned (non planifiée)")] string Reason = "completed");

internal static class IssueText
{
    public static List<string> Split(string? labels) =>
        (labels ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
}

public sealed class CreateIssueReaction(IHttpClientFactory httpClients, GitHubOptions options)
    : Reaction<CreateIssueParams, IssueRefOutput>
{
    public override string Type => "github.create_issue";
    public override string Description => "Crée une issue dans un dépôt.";

    protected override async Task<IssueRefOutput> ExecuteAsync(CreateIssueParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await GitHubApi.RequiredTokenAsync(ctx.Connection, options, ct);
        var json = await GitHubApi.SendAsync(httpClients.CreateClient(GitHubConnector.HttpClientName), HttpMethod.Post,
            GitHubApi.Repo(p.Owner, p.Repo) + "/issues",
            new { title = p.Title, body = p.Body ?? "", labels = IssueText.Split(p.Labels) }, token, ct);
        return new IssueRefOutput((int)json.Num("number"), json.Str("html_url"));
    }
}

public sealed class AddLabelReaction(IHttpClientFactory httpClients, GitHubOptions options)
    : Reaction<AddLabelParams, AddLabelOutput>
{
    public override string Type => "github.add_label";
    public override string Description => "Ajoute des étiquettes à une issue ou une pull request.";

    protected override async Task<AddLabelOutput> ExecuteAsync(AddLabelParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await GitHubApi.RequiredTokenAsync(ctx.Connection, options, ct);
        var json = await GitHubApi.SendAsync(httpClients.CreateClient(GitHubConnector.HttpClientName), HttpMethod.Post,
            $"{GitHubApi.Repo(p.Owner, p.Repo)}/issues/{p.IssueNumber}/labels",
            new { labels = IssueText.Split(p.Labels) }, token, ct);
        return new AddLabelOutput(string.Join(", ", GitHubApi.Items(json).Select(l => l.Str("name"))));
    }
}

public sealed class CloseIssueReaction(IHttpClientFactory httpClients, GitHubOptions options)
    : Reaction<CloseIssueParams, IssueRefOutput>
{
    public override string Type => "github.close_issue";
    public override string Description => "Ferme une issue.";

    protected override async Task<IssueRefOutput> ExecuteAsync(CloseIssueParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await GitHubApi.RequiredTokenAsync(ctx.Connection, options, ct);
        var json = await GitHubApi.SendAsync(httpClients.CreateClient(GitHubConnector.HttpClientName), HttpMethod.Patch,
            $"{GitHubApi.Repo(p.Owner, p.Repo)}/issues/{p.IssueNumber}",
            new { state = "closed", state_reason = p.Reason }, token, ct);
        return new IssueRefOutput((int)json.Num("number"), json.Str("html_url"));
    }
}
