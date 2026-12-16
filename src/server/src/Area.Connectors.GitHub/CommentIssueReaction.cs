using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

public sealed record CommentIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.OwnerPattern, ErrorMessage = GitHubNames.OwnerMessage),
        Description("Propriétaire du dépôt (utilisateur ou organisation)")] string Owner,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitHubNames.RepoPattern, ErrorMessage = GitHubNames.RepoMessage),
        Description("Nom du dépôt")] string Repo,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, int.MaxValue, ErrorMessage = "Le champ {0} doit être un numéro d'issue : un nombre entier à partir de 1."),
        Description("Numéro de l'issue à commenter")] int IssueNumber,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(65536, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Texte du commentaire, au format markdown de GitHub")] string Body);

public sealed record CommentIssueOutput(
    [property: Description("Adresse web du commentaire créé")] string Url);

/// <summary>The only field of GitHub's answer to a new comment that this connector reads.</summary>
internal sealed record GitHubComment(string? HtmlUrl);

/// <summary>Posts a comment on an issue of a repository.</summary>
public sealed class CommentIssueReaction(IHttpClientFactory httpClients, GitHubOptions options)
    : Reaction<CommentIssueParams, CommentIssueOutput>
{
    public override string Type => "github.comment_issue";

    public override string Description => "Publie un commentaire sur une issue d'un dépôt.";

    protected override async Task<CommentIssueOutput> ExecuteAsync(
        CommentIssueParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{Uri.EscapeDataString(parameters.Owner)}/{Uri.EscapeDataString(parameters.Repo)}"
            + $"/issues/{parameters.IssueNumber}/comments";
        var token = await GitHubApi.TokenAsync(ctx.Connection, options, ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { body = parameters.Body }),
        };
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("area-server");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        // GitHub has no idempotency header on this endpoint: when the engine retries a step whose first attempt
        // reached GitHub but lost the answer, the comment appears twice. The key is therefore never sent;
        // it only goes into the error messages so that a failed step can be traced.
        try
        {
            using var response = await httpClients.CreateClient(GitHubConnector.HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw await FailureAsync(response, parameters, ctx.IdempotencyKey, ct);
            }

            var comment = await response.Content.ReadFromJsonAsync<GitHubComment>(GitHubJson.Options, ct);
            if (string.IsNullOrEmpty(comment?.HtmlUrl))
            {
                // The comment may exist, but without its address the step cannot report it: retrying is the lesser evil.
                throw new TransientNodeException($"GitHub accepted the comment but did not return its address (step {ctx.IdempotencyKey}).");
            }

            return new CommentIssueOutput(comment.HtmlUrl);
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"GitHub is unreachable: {e.Message} (step {ctx.IdempotencyKey}).");
        }
        catch (JsonException)
        {
            // Same reasoning as a missing html_url: a 2xx whose body cannot be read may still have created the comment.
            throw new TransientNodeException($"GitHub answered with a body that is not the expected comment (step {ctx.IdempotencyKey}).");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException($"GitHub did not answer in time (step {ctx.IdempotencyKey}).");
        }
    }

    private static async Task<Exception> FailureAsync(
        HttpResponseMessage response, CommentIssueParams p, string step, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var retryAfter = response.Headers.RetryAfter?.Delta;

        // GitHub signals its rate limits with 429, or with a 403 that carries either the exhausted-quota header,
        // a Retry-After (secondary limit) or a message saying so. They clear with time, so the step is retried.
        // Any other 403 is a permission problem that waiting does not fix.
        var rateLimited = response.StatusCode == HttpStatusCode.TooManyRequests
            || response.StatusCode == HttpStatusCode.Forbidden
                && (retryAfter is not null
                    || response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0")
                    || (await response.Content.ReadAsStringAsync(ct)).Contains("rate limit", StringComparison.OrdinalIgnoreCase));
        if (rateLimited)
        {
            return new TransientNodeException($"GitHub asked to slow down (HTTP {status}, step {step}).", retryAfter);
        }

        return response.StatusCode switch
        {
            // A rejected token stays rejected until the user reconnects, so retrying cannot help.
            HttpStatusCode.Unauthorized =>
                new PermanentNodeException("github_unauthorized", "GitHub rejected the token."),

            // The token is valid but may not comment here (no write access to a private repository, issues locked or disabled).
            HttpStatusCode.Forbidden =>
                new PermanentNodeException("github_forbidden", $"GitHub refused the comment on {p.Owner}/{p.Repo}#{p.IssueNumber}: the token lacks the permission (HTTP 403)."),

            // GitHub answers 404 for a repository or an issue that does not exist, and also for one this token cannot see.
            // A deleted issue answers 410. Neither changes on retry.
            HttpStatusCode.NotFound or HttpStatusCode.Gone =>
                new PermanentNodeException("issue_not_found", $"GitHub issue {p.Owner}/{p.Repo}#{p.IssueNumber} does not exist or is not visible to this token (HTTP {status})."),

            // Body validation failed (for example it is empty once trimmed); the same text will be refused again.
            HttpStatusCode.UnprocessableEntity =>
                new PermanentNodeException("comment_rejected", "GitHub refused the comment body (HTTP 422)."),

            // Anything else below 500 is a request GitHub will not accept as sent; a 5xx is GitHub's own failure and may pass.
            _ when status < 500 =>
                new PermanentNodeException("github_rejected", $"GitHub refused the request (HTTP {status})."),
            _ => new TransientNodeException($"GitHub answered HTTP {status} (step {step}).", retryAfter),
        };
    }
}
