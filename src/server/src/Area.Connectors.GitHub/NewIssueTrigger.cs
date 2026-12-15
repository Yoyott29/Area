using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

public sealed record NewIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo);

public sealed record NewIssueOutput(
    [property: Description("Numéro de l'issue dans le dépôt")] int Number,
    [property: Description("Titre de l'issue")] string Title,
    [property: Description("Adresse web de l'issue")] string Url,
    [property: Description("Identifiant de l'utilisateur qui a ouvert l'issue")] string Author,
    [property: Description("Noms des étiquettes de l'issue")] IReadOnlyList<string> Labels);

/// <summary>
/// Fires once for each issue opened in a repository. The first poll only records where the repository
/// stands: an issue somebody opened before the workflow existed is not news, so nothing fires for it.
/// </summary>
public sealed class NewIssueTrigger(IHttpClientFactory httpClients, GitHubOptions options)
    : Trigger<NewIssueParams, NewIssueOutput>
{
    public override string Type => "github.new_issue";

    public override string Description => "Se déclenche quand une issue est ouverte dans un dépôt.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewIssueParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var credential = await GitHubCredential.ResolveAsync(ctx.Connection, options, ct);
        var issues = await FetchOpenIssuesAsync(parameters, credential, ct);

        // The cursor is the highest issue id seen. Issue ids only grow, so "id above the cursor" means
        // "opened since the last poll", and a restart does not replay old issues.
        long? cursor = ctx.Cursor is { ValueKind: JsonValueKind.Number } stored && stored.TryGetInt64(out var id) ? id : null;
        var fresh = issues.OrderBy(i => i.Id).Where(i => i.Id > (cursor ?? 0)).ToList();

        if (cursor is null)
        {
            // First poll: store where the repository stands and fire for nothing. The issues already
            // open were opened before this workflow asked to be told about them, so answering now would
            // reply to a request nobody made. An empty repository stores 0, and every issue opened from
            // then on fires exactly once.
            fresh = [];
            cursor = issues.Count > 0 ? issues.Max(i => i.Id) : 0;
        }
        else if (fresh.Count > 0)
        {
            cursor = fresh[^1].Id;
        }

        var events = fresh.Select(i => Event(i.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), ToOutput(i))).ToList();
        return new PollResult(events, JsonSerializer.SerializeToElement(cursor.Value));
    }

    private static NewIssueOutput ToOutput(GitHubIssue issue) =>
        new(issue.Number, issue.Title, issue.HtmlUrl, issue.User.Login, issue.Labels.Select(l => l.Name).ToList());

    private async Task<List<GitHubIssue>> FetchOpenIssuesAsync(
        NewIssueParams p, GitHubCredential credential, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{Uri.EscapeDataString(p.Owner)}/{Uri.EscapeDataString(p.Repo)}"
            + "/issues?state=open&per_page=20&sort=created&direction=desc";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("area-server");
        credential.Authorize(request);

        try
        {
            using var response = await httpClients.CreateClient(GitHubConnector.HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response, p, credential);
            }

            var all = await response.Content.ReadFromJsonAsync<List<GitHubIssue>>(GitHubJson.Options, ct) ?? [];
            // The issues endpoint also lists pull requests; they carry a "pull_request" key.
            return all.Where(i => i.PullRequest is null).ToList();
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"GitHub is unreachable: {e.Message}");
        }
        catch (JsonException)
        {
            throw new TransientNodeException("GitHub answered with a body that is not the expected list of issues.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("GitHub did not answer in time.");
        }
    }

    private static Exception Failure(HttpResponseMessage response, NewIssueParams p, GitHubCredential credential)
    {
        // The deployment token is shared and a 401 on it has passed before; a user's grant refused is revoked.
        if (response.StatusCode == HttpStatusCode.Unauthorized && credential.Source == GitHubCredentialSource.UserGrant)
        {
            return credential.Unauthorized();
        }

        var status = (int)response.StatusCode;
        var rateLimited = response.StatusCode == HttpStatusCode.TooManyRequests
            || response.Headers.RetryAfter is not null
            || response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0");
        if (rateLimited)
        {
            return new TransientNodeException($"GitHub asked to slow down (HTTP {status}).", response.Headers.RetryAfter?.Delta);
        }

        // A repository that is missing, moved away or private for this token never gets better on retry.
        return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Gone
            ? new PermanentNodeException("repository_unavailable", $"GitHub repository {p.Owner}/{p.Repo} does not exist or is private (HTTP {status}).")
            : new TransientNodeException($"GitHub answered HTTP {status}.");
    }
}
