using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

public sealed record NewPullRequestParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo);

public sealed record NewPullRequestOutput(
    [property: Description("Numéro de la pull request dans le dépôt")] int Number,
    [property: Description("Titre de la pull request")] string Title,
    [property: Description("Adresse web de la pull request")] string Url,
    [property: Description("Identifiant de l'utilisateur qui a ouvert la pull request")] string Author,
    [property: Description("Branche à fusionner")] string HeadBranch,
    [property: Description("Branche dans laquelle fusionner")] string BaseBranch,
    [property: Description("Vrai si la pull request est un brouillon")] bool Draft);

/// <summary>The fields of a GitHub pull request this connector reads, as the REST API names them.</summary>
internal sealed record GitHubPullRequest(
    long Id,
    int Number,
    string Title,
    string HtmlUrl,
    GitHubUser User,
    GitHubBranch Head,
    GitHubBranch Base,
    bool Draft);

internal sealed record GitHubBranch(string Ref);

/// <summary>
/// Fires once for each pull request opened in a repository, with the discipline of <see cref="NewIssueTrigger"/>:
/// the first poll only records where the repository stands, then each id above the cursor fires once.
/// A pull request closed and reopened keeps its id, so it does not fire again.
/// </summary>
public sealed class NewPullRequestTrigger(IHttpClientFactory httpClients, GitHubOptions options)
    : Trigger<NewPullRequestParams, NewPullRequestOutput>
{
    public override string Type => "github.new_pull_request";

    public override string Description => "Se déclenche quand une pull request est ouverte dans un dépôt.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewPullRequestParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var pulls = await GitHubPolling.FetchAsync<GitHubPullRequest>(
            httpClients, options, parameters.Owner, parameters.Repo,
            "pulls?state=open&per_page=20&sort=created&direction=desc", "pull requests", ct);
        var (fresh, cursor) = GitHubPolling.Advance(pulls, p => p.Id, ctx.Cursor);

        var events = fresh.Select(p => Event(p.Id.ToString(CultureInfo.InvariantCulture), ToOutput(p))).ToList();
        return new PollResult(events, cursor);
    }

    private static NewPullRequestOutput ToOutput(GitHubPullRequest pull) =>
        new(pull.Number, pull.Title, pull.HtmlUrl, pull.User.Login, pull.Head.Ref, pull.Base.Ref, pull.Draft);
}
