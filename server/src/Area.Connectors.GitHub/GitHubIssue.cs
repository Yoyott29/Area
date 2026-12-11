using System.Text.Json;

namespace Area.Connectors.GitHub;

/// <summary>The fields of a GitHub issue this connector reads, as the REST API names them.</summary>
internal sealed record GitHubIssue(
    long Id,
    int Number,
    string Title,
    string HtmlUrl,
    GitHubUser User,
    List<GitHubLabel> Labels,
    JsonElement? PullRequest);

internal sealed record GitHubUser(string Login);

internal sealed record GitHubLabel(string Name);

internal static class GitHubJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
