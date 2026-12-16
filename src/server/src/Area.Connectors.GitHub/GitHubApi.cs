using System.Net.Http.Headers;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

/// <summary>Token resolution and calls shared by the GitHub nodes added after the first two.</summary>
internal static class GitHubApi
{
    private const string Service = "GitHub";

    /// <summary>The user's connection first, then GITHUB_TOKEN, else null (anonymous, read-only).</summary>
    public static async Task<string?> TokenAsync(IConnectionAccessor connection, GitHubOptions options, CancellationToken ct)
    {
        try
        {
            var token = await Credentials.ReadAsync(connection, "token", ct);
            if (!string.IsNullOrWhiteSpace(token))
            {
                return token;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // No usable connection: fall back to the server token.
        }
        return options.Token;
    }

    public static async Task<string> RequiredTokenAsync(IConnectionAccessor connection, GitHubOptions options, CancellationToken ct) =>
        await TokenAsync(connection, options, ct)
        ?? throw new PermanentNodeException("not_connected", "GitHub is not connected and GITHUB_TOKEN is not set.");

    public static Action<HttpRequestMessage> Auth(string? token, string accept = "application/vnd.github+json") => r =>
    {
        r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        r.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (token is not null)
        {
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    };

    public static string Repo(string owner, string repo) =>
        $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}";

    public static Task<JsonElement> GetAsync(HttpClient http, string url, string? token, CancellationToken ct, string accept = "application/vnd.github+json") =>
        ConnectorHttp.GetJsonAsync(http, url, ct, Auth(token, accept), Service);

    public static Task<JsonElement> SendAsync(HttpClient http, HttpMethod method, string url, object body, string token, CancellationToken ct) =>
        ConnectorHttp.SendJsonAsync(http, method, url, body, ct, Auth(token), Service);

    public static IEnumerable<JsonElement> Items(JsonElement array) =>
        array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

    /// <summary>
    /// Shared "new item" logic. The cursor holds the keys already seen. First poll: silent (what exists predates the
    /// workflow). A manual run returns the items newest first so the latest one can be tried at once.
    /// </summary>
    public static PollResult NewItems(TriggerContext ctx, IReadOnlyList<TriggerEvent> newestFirst)
    {
        HashSet<string>? seen = ctx.Cursor is { ValueKind: JsonValueKind.Array } a
            ? a.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToHashSet()
            : null;
        IReadOnlyList<TriggerEvent> events = ctx.Manual ? newestFirst
            : seen is null ? []
            : newestFirst.Where(e => !seen.Contains(e.Key)).Reverse().ToList();
        var next = newestFirst.Select(e => e.Key).Concat(seen ?? []).Distinct().Take(100).ToList();
        return new PollResult(events, JsonSerializer.SerializeToElement(next));
    }
}
