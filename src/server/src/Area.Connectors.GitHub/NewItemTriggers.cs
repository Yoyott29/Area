using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

public sealed record RepoParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo);

public sealed record CommitParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo,
    [property: StringLength(250, ErrorMessage = ValidationMessages.MaxLength),
        Description("Branche à surveiller (la branche par défaut si vide)")] string? Branch = null);

public sealed record NewPullRequestOutput(
    [property: Description("Numéro de la pull request")] int Number,
    [property: Description("Titre de la pull request")] string Title,
    [property: Description("Adresse web de la pull request")] string Url,
    [property: Description("Auteur de la pull request")] string Author,
    [property: Description("Branche source")] string HeadBranch,
    [property: Description("Branche cible")] string BaseBranch,
    [property: Description("Vrai si la pull request est un brouillon")] bool Draft);

public sealed record NewReleaseOutput(
    [property: Description("Étiquette (tag) de la version")] string Tag,
    [property: Description("Nom de la version")] string Name,
    [property: Description("Adresse web de la version")] string Url,
    [property: Description("Auteur de la version")] string Author,
    [property: Description("Notes de version")] string Body,
    [property: Description("Vrai si c'est une pré-version")] bool Prerelease);

public sealed record NewStarOutput(
    [property: Description("Identifiant de l'utilisateur qui a mis une étoile")] string User,
    [property: Description("Adresse du profil de l'utilisateur")] string Url,
    [property: Description("Date de l'étoile, au format ISO 8601")] string StarredAt);

public sealed record NewCommitOutput(
    [property: Description("Hash complet du commit")] string Sha,
    [property: Description("Première ligne du message de commit")] string Message,
    [property: Description("Nom de l'auteur du commit")] string Author,
    [property: Description("Adresse web du commit")] string Url,
    [property: Description("Date du commit, au format ISO 8601")] string Date);

public sealed record NewForkOutput(
    [property: Description("Nom complet du fork (propriétaire/dépôt)")] string FullName,
    [property: Description("Propriétaire du fork")] string Owner,
    [property: Description("Adresse web du fork")] string Url);

/// <summary>Base of the "new item in a repository" triggers: fetch recent items, let <see cref="GitHubApi.NewItems"/> dedupe.</summary>
public abstract class GitHubListTrigger<TParams, TOutput>(IHttpClientFactory httpClients, GitHubOptions options)
    : Trigger<TParams, TOutput>
    where TParams : class
    where TOutput : class
{
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(2);

    protected abstract Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, TParams p, string? token, CancellationToken ct);

    protected override async Task<PollResult> PollAsync(TParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var token = await GitHubApi.TokenAsync(ctx.Connection, options, ct);
        var items = await FetchAsync(httpClients.CreateClient(GitHubConnector.HttpClientName), parameters, token, ct);
        return GitHubApi.NewItems(ctx, items);
    }

    protected static TriggerEvent Ev(string key, TOutput output) => Event(key, output);
}

public sealed class NewPullRequestTrigger(IHttpClientFactory h, GitHubOptions o) : GitHubListTrigger<RepoParams, NewPullRequestOutput>(h, o)
{
    public override string Type => "github.new_pull_request";
    public override string Description => "Se déclenche quand une pull request est ouverte dans un dépôt.";

    protected override async Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, RepoParams p, string? token, CancellationToken ct)
    {
        var json = await GitHubApi.GetAsync(http, GitHubApi.Repo(p.Owner, p.Repo) + "/pulls?state=open&sort=created&direction=desc&per_page=10", token, ct);
        return GitHubApi.Items(json).Take(10).Select(i => Ev("pr:" + i.Num("id"), new NewPullRequestOutput(
            (int)i.Num("number"), i.Str("title"), i.Str("html_url"), i.GetProperty("user").Str("login"),
            i.GetProperty("head").Str("ref"), i.GetProperty("base").Str("ref"),
            i.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True))).ToList();
    }
}

public sealed class NewReleaseTrigger(IHttpClientFactory h, GitHubOptions o) : GitHubListTrigger<RepoParams, NewReleaseOutput>(h, o)
{
    public override string Type => "github.new_release";
    public override string Description => "Se déclenche quand une version (release) est publiée dans un dépôt.";

    protected override async Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, RepoParams p, string? token, CancellationToken ct)
    {
        var json = await GitHubApi.GetAsync(http, GitHubApi.Repo(p.Owner, p.Repo) + "/releases?per_page=10", token, ct);
        return GitHubApi.Items(json).Where(i => i.Str("draft") != "true").Take(10).Select(i => Ev("release:" + i.Num("id"), new NewReleaseOutput(
            i.Str("tag_name"), i.Str("name") is { Length: > 0 } n ? n : i.Str("tag_name"), i.Str("html_url"),
            i.TryGetProperty("author", out var a) ? a.Str("login") : "", i.Str("body"),
            i.Str("prerelease") == "true"))).ToList();
    }
}

public sealed class NewStarTrigger(IHttpClientFactory h, GitHubOptions o) : GitHubListTrigger<RepoParams, NewStarOutput>(h, o)
{
    private const int PageSize = 30;

    public override string Type => "github.new_star";
    public override string Description => "Se déclenche quand quelqu'un ajoute une étoile à un dépôt.";

    protected override async Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, RepoParams p, string? token, CancellationToken ct)
    {
        var repoUrl = GitHubApi.Repo(p.Owner, p.Repo);
        var count = (int)(await GitHubApi.GetAsync(http, repoUrl, token, ct)).Num("stargazers_count");
        if (count == 0)
        {
            return [];
        }
        // Stargazers are listed oldest first: the newest sit on the last page.
        var page = (count + PageSize - 1) / PageSize;
        var json = await GitHubApi.GetAsync(http, $"{repoUrl}/stargazers?per_page={PageSize}&page={page}", token, ct, "application/vnd.github.star+json");
        return GitHubApi.Items(json).Reverse().Take(10).Select(i => Ev("star:" + i.GetProperty("user").Str("login"), new NewStarOutput(
            i.GetProperty("user").Str("login"), i.GetProperty("user").Str("html_url"), i.Str("starred_at")))).ToList();
    }
}

public sealed class NewCommitTrigger(IHttpClientFactory h, GitHubOptions o) : GitHubListTrigger<CommitParams, NewCommitOutput>(h, o)
{
    public override string Type => "github.new_commit";
    public override string Description => "Se déclenche à chaque nouveau commit sur une branche d'un dépôt.";

    protected override async Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, CommitParams p, string? token, CancellationToken ct)
    {
        var url = GitHubApi.Repo(p.Owner, p.Repo) + "/commits?per_page=10"
            + (string.IsNullOrWhiteSpace(p.Branch) ? "" : "&sha=" + Uri.EscapeDataString(p.Branch.Trim()));
        var json = await GitHubApi.GetAsync(http, url, token, ct);
        return GitHubApi.Items(json).Take(10).Select(i =>
        {
            var commit = i.GetProperty("commit");
            var message = commit.Str("message");
            var author = commit.TryGetProperty("author", out var a) ? a : default;
            return Ev("commit:" + i.Str("sha"), new NewCommitOutput(
                i.Str("sha"), message.Split('\n')[0], author.Str("name"), i.Str("html_url"), author.Str("date")));
        }).ToList();
    }
}

public sealed class NewForkTrigger(IHttpClientFactory h, GitHubOptions o) : GitHubListTrigger<RepoParams, NewForkOutput>(h, o)
{
    public override string Type => "github.new_fork";
    public override string Description => "Se déclenche quand un dépôt est forké.";

    protected override async Task<IReadOnlyList<TriggerEvent>> FetchAsync(HttpClient http, RepoParams p, string? token, CancellationToken ct)
    {
        var json = await GitHubApi.GetAsync(http, GitHubApi.Repo(p.Owner, p.Repo) + "/forks?sort=newest&per_page=10", token, ct);
        return GitHubApi.Items(json).Take(10).Select(i => Ev("fork:" + i.Num("id"), new NewForkOutput(
            i.Str("full_name"), i.GetProperty("owner").Str("login"), i.Str("html_url")))).ToList();
    }
}
