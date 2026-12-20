using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitLab;

/// <summary>
/// The GitLab REST API calls both nodes share: the token, the request itself, and the mapping of every
/// failure to <see cref="PermanentNodeException"/> or <see cref="TransientNodeException"/>, because the
/// engine retries only the transient ones.
/// </summary>
internal sealed class GitLabHttp(IHttpClientFactory httpFactory, GitLabOptions options)
{
    /// <summary>Pages read in one poll, so that a project with an enormous backlog cannot keep a poll busy.</summary>
    public const int MaxPages = 10;

    // GitLab answers snake_case, like the node parameters, but is read leniently.
    private static readonly JsonSerializerOptions GitLabJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>
    /// The user's stored GitLab connection. Its own failures pass through untouched: not_connected and
    /// reconnect_required are permanent, a provider that is down is transient, and the engine already
    /// tells them apart.
    /// </summary>
    public static async Task<string> ResolveTokenAsync(IConnectionAccessor connection, CancellationToken ct)
    {
        var token = await connection.GetAccessTokenAsync(ct);
        return string.IsNullOrWhiteSpace(token)
            ? throw new PermanentNodeException("not_connected", "No GitLab account is connected.")
            : token;
    }

    /// <summary>
    /// The open issues of a project, newest first, <paramref name="perPage"/> per request. With
    /// <paramref name="knownId"/> it keeps following X-Next-Page until a page holds an issue at or below that
    /// id, so every issue above it is read whatever the size of the burst; without it, one page.
    /// Needs the read_api scope.
    /// </summary>
    public async Task<List<GitLabIssue>> ListOpenIssuesAsync(
        string project, int perPage, long? knownId, string token, CancellationToken ct)
    {
        var issues = new List<GitLabIssue>();
        var url = $"{options.ApiRoot}/projects/{ProjectSegment(project)}/issues"
            + $"?state=opened&order_by=created_at&sort=desc&per_page={perPage}";
        var next = 1;
        for (var pages = 1; ; pages++)
        {
            var page = await SendAsync<List<GitLabIssue>>(
                new HttpRequestMessage(HttpMethod.Get, next == 1 ? url : $"{url}&page={next}"),
                token,
                "read_api",
                $"GitLab project {project}",
                list => list.All(issue => issue.Id > 0 && issue.Iid > 0),
                ct);
            issues.AddRange(page.Body);

            // X-Next-Page is empty on the last page; a number that does not move forward would loop.
            var reachedKnown = knownId is { } known && page.Body.Any(issue => issue.Id <= known);
            if (knownId is null || reachedKnown || pages >= MaxPages
                || !int.TryParse(page.NextPage, out var following) || following <= next)
            {
                return issues;
            }
            next = following;
        }
    }

    /// <summary>Posts a note on an issue of a project. Needs the api scope.</summary>
    public async Task<GitLabNote> PostNoteAsync(string project, int issueIid, string body, string token, CancellationToken ct)
    {
        // The text travels in a JSON body only: nothing of it reaches the URL.
        var request = new HttpRequestMessage(
            HttpMethod.Post, $"{options.ApiRoot}/projects/{ProjectSegment(project)}/issues/{issueIid}/notes")
        {
            Content = JsonContent.Create(new { body }),
        };
        return (await SendAsync<GitLabNote>(
            request, token, "api", $"GitLab project {project} or its issue #{issueIid}", note => note.Id > 0, ct)).Body;
    }

    /// <summary>
    /// The project as the single path segment GitLab wants: a numeric id as is, a "group/project" path escaped
    /// once ("group%2Fproject"). The parameters' pattern lets no '%' through, so nothing is escaped twice.
    /// </summary>
    internal static string ProjectSegment(string project) => Uri.EscapeDataString(project);

    private async Task<Page<T>> SendAsync<T>(
        HttpRequestMessage request, string token, string scope, string subject, Func<T, bool> wellFormed, CancellationToken ct)
        where T : class
    {
        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            try
            {
                using var response = await httpFactory.CreateClient(GitLabConnector.HttpClientName).SendAsync(request, ct);
                var text = await response.Content.ReadAsStringAsync(ct);
                if (!response.IsSuccessStatusCode)
                {
                    throw Classify(response, text, scope, subject);
                }

                T? parsed;
                try
                {
                    parsed = JsonSerializer.Deserialize<T>(text, GitLabJson);
                }
                catch (JsonException)
                {
                    parsed = null;
                }
                return parsed is not null && wellFormed(parsed)
                    ? new Page<T>(parsed, response.Headers.TryGetValues("X-Next-Page", out var next) ? next.FirstOrDefault() : null)
                    : throw new TransientNodeException($"GitLab answered something that is not the expected JSON: {Shorten(text)}");
            }
            catch (HttpRequestException e)
            {
                throw new TransientNodeException($"GitLab could not be reached: {e.Message}");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // HttpClient's own timeout, not the engine stopping us: worth another try.
                throw new TransientNodeException("GitLab did not answer in time.");
            }
        }
    }

    private static Exception Classify(HttpResponseMessage response, string text, string scope, string subject)
    {
        var status = (int)response.StatusCode;
        return status switch
        {
            // The OAuth layer has already tried the refresh token, so a 401 here is final.
            401 => new PermanentNodeException(
                "gitlab_unauthorized",
                "GitLab refused the token (HTTP 401): it is expired or revoked. Connect GitLab again from the Services page."),

            // A 403 is a token without the scope of this call, or an account without the right on the project:
            // the user has to reconnect with the scope granted, or use an account that has the right.
            403 => new PermanentNodeException(
                "gitlab_unauthorized",
                $"GitLab refused the request (HTTP 403): the token may lack the {scope} scope this node needs, or the account may lack "
                + "the permission on this project. Connect GitLab again from the Services page with that scope granted."),

            // GitLab answers 404 for a project that does not exist and for one this token cannot see.
            404 => new PermanentNodeException(
                "gitlab_not_found", $"{subject} does not exist or is not visible to this token (HTTP 404)."),

            // Rate limiting clears with time; Retry-After says how long.
            429 => new TransientNodeException("GitLab asked to slow down (HTTP 429).", RetryAfter(response)),
            >= 500 => new TransientNodeException($"GitLab answered {status}: {Shorten(text)}", RetryAfter(response)),

            _ => new PermanentNodeException("gitlab_rejected", $"GitLab refused the request (HTTP {status}): {Shorten(text)}"),
        };
    }

    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } when date > DateTimeOffset.UtcNow => date - DateTimeOffset.UtcNow,
            _ => null,
        };

    // GitLab bodies are small JSON documents; the cap only keeps a broken proxy page out of the history.
    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300] + "...";

    private sealed record Page<T>(T Body, string? NextPage);
}

/// <summary>The fields of a GitLab issue this connector reads. <c>Id</c> is global; <c>Iid</c> numbers it inside its project.</summary>
internal sealed record GitLabIssue(
    long Id, long Iid, string? Title, string? WebUrl, string? CreatedAt, GitLabAuthor? Author, bool? Confidential);

internal sealed record GitLabAuthor(string? Username);

/// <summary>The only field of GitLab's answer to a new note that this connector reads.</summary>
internal sealed record GitLabNote(long Id);
