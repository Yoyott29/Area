using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.GitLab;

namespace Area.Connectors.Tests;

/// <summary>Runs the two GitLab nodes the way the engine does: parameters as JSON, a connection, a cursor.</summary>
public static class GitLabCalls
{
    public const string Token = "stored-token";

    public const string DefaultTriggerParameters = """{ "project": "group/project" }""";

    public const string DefaultReactionParameters = """{ "project": "group/project", "issue_iid": 7, "body": "hi" }""";

    public static Task<PollResult> Poll(
        IHttpClientFactory gitlab,
        JsonElement? cursor,
        string? parameters = null,
        IConnectionAccessor? connection = null,
        GitLabOptions? options = null,
        CancellationToken ct = default) =>
        new NewIssueTrigger(gitlab, options ?? new GitLabOptions(null)).PollAsync(
            new TriggerContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                JsonDocument.Parse(parameters ?? DefaultTriggerParameters).RootElement,
                cursor,
                connection ?? new Connected(Token)),
            ct);

    public static Task<JsonObject> Comment(
        IHttpClientFactory gitlab,
        string? parameters = null,
        IConnectionAccessor? connection = null,
        GitLabOptions? options = null) =>
        new CommentOnIssueReaction(gitlab, options ?? new GitLabOptions(null)).ExecuteAsync(
            new ReactionContext(
                Guid.NewGuid(),
                "run-1/step-1",
                JsonDocument.Parse(parameters ?? DefaultReactionParameters).RootElement,
                connection ?? new Connected(Token)),
            CancellationToken.None);
}

/// <summary>Stands in for the GitLab REST API: records every request and answers from a script.</summary>
public sealed class FakeGitLab : HttpMessageHandler, IHttpClientFactory
{
    public sealed record Recorded(HttpMethod Method, Uri Uri, string? Authorization, string? ContentType, string? Body)
    {
        public JsonElement Json => JsonDocument.Parse(Body!).RootElement;

        /// <summary>The path as sent: a '/' inside a project path stays the three characters %2F.</summary>
        public string Path => Uri.AbsolutePath;

        public string? Query(string name) =>
            Uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair[0] == name)
                .Select(pair => WebUtility.UrlDecode(pair[1]))
                .FirstOrDefault();
    }

    private readonly Func<Recorded, HttpResponseMessage> respond;

    public FakeGitLab(Func<Recorded, HttpResponseMessage> respond) => this.respond = respond;

    public List<Recorded> Requests { get; } = [];

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // A real handler stops when its token is cancelled, before it sends anything.
        ct.ThrowIfCancellationRequested();

        // Read the body now: the caller disposes the request once the call returns.
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        var recorded = new Recorded(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            request.Content?.Headers.ContentType?.MediaType,
            body);
        Requests.Add(recorded);
        return respond(recorded);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>What GitLab says for most failures: the status and a small JSON message.</summary>
    public static HttpResponseMessage Error(HttpStatusCode status, string message = "failure") =>
        Json(JsonSerializer.Serialize(new { message }), status);

    public static HttpResponseMessage Created(long noteId) =>
        Json(JsonSerializer.Serialize(new { id = noteId, body = "x" }), HttpStatusCode.Created);
}

/// <summary>
/// The open issues of one GitLab project, served the way the issues endpoint does: newest first, cut into
/// pages of per_page, with X-Next-Page naming the following page and left empty on the last one.
/// </summary>
public sealed class FakeProject
{
    public sealed record Issue(
        long Id,
        long Iid,
        string Title = "Something broke",
        string? Username = "alice",
        bool? Confidential = false,
        string? UpdatedAt = null)
    {
        // Ids come from a database sequence, so a later issue has a later creation date.
        public string CreatedAt =>
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(Id)
                .ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        public string WebUrl => $"https://gitlab.com/group/project/-/issues/{Iid}";
    }

    public List<Issue> Issues { get; } = [];

    public FakeGitLab GitLab { get; }

    public FakeProject() => GitLab = new FakeGitLab(Answer);

    public Issue Add(long id, long? iid = null, string title = "Something broke", string? username = "alice", bool? confidential = false)
    {
        var issue = new Issue(id, iid ?? id, title, username, confidential);
        Issues.Add(issue);
        return issue;
    }

    /// <summary>Somebody edits, comments on or labels the issue: its updated_at moves, nothing else does.</summary>
    public void Touch(long id) =>
        Issues[Issues.FindIndex(i => i.Id == id)] = Issues.Single(i => i.Id == id) with { UpdatedAt = "2026-06-01T00:00:00.000Z" };

    private HttpResponseMessage Answer(FakeGitLab.Recorded request)
    {
        var perPage = int.Parse(request.Query("per_page")!, CultureInfo.InvariantCulture);
        var page = request.Query("page") is { } number ? int.Parse(number, CultureInfo.InvariantCulture) : 1;

        var newestFirst = Issues.OrderByDescending(i => i.Id).ToList();
        var pageOfIssues = newestFirst.Skip((page - 1) * perPage).Take(perPage).Select(Render);

        var response = FakeGitLab.Json(JsonSerializer.Serialize(pageOfIssues));
        var next = page * perPage < newestFirst.Count ? (page + 1).ToString(CultureInfo.InvariantCulture) : "";
        response.Headers.TryAddWithoutValidation("X-Next-Page", next);
        return response;
    }

    // A field a test sets to null is left out of the answer, so a test can check what the connector does without it.
    private static Dictionary<string, object> Render(Issue issue)
    {
        var json = new Dictionary<string, object>
        {
            ["id"] = issue.Id,
            ["iid"] = issue.Iid,
            ["title"] = issue.Title,
            ["state"] = "opened",
            ["web_url"] = issue.WebUrl,
            ["created_at"] = issue.CreatedAt,
            ["updated_at"] = issue.UpdatedAt ?? issue.CreatedAt,
        };
        if (issue.Username is not null)
        {
            json["author"] = new { id = 1, username = issue.Username };
        }
        if (issue.Confidential is { } confidential)
        {
            json["confidential"] = confidential;
        }
        return json;
    }
}
