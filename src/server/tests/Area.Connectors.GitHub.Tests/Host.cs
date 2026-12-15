using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.GitHub;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub.Tests;

/// <summary>Builds the triggers through the real registration, with a fake handler behind the HttpClient.</summary>
internal static class Host
{
    internal static NewIssueTrigger Create(FakeHandler handler, string? token = null) => Build<NewIssueTrigger>(handler, token);

    internal static NewPullRequestTrigger CreatePullRequestTrigger(FakeHandler handler, string? token = null) =>
        Build<NewPullRequestTrigger>(handler, token);

    private static T Build<T>(FakeHandler handler, string? token)
    {
        var settings = new Dictionary<string, string?> { ["GITHUB_TOKEN"] = token };
        var services = new ServiceCollection();
        services.AddGitHubConnector(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddHttpClient(GitHubConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<INodeType>().OfType<T>().Single();
    }

    internal static string Issue(long id, int number, string[]? labels = null, bool pullRequest = false) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["id"] = id,
            ["number"] = number,
            ["title"] = $"Issue {number}",
            ["html_url"] = $"https://github.com/octo/demo/issues/{number}",
            ["user"] = new { login = "alice" },
            ["labels"] = (labels ?? []).Select(l => new { name = l, color = "ff0000" }).ToArray(),
            ["pull_request"] = pullRequest ? new { url = "x" } : null!,
        }.Where(p => p.Value is not null).ToDictionary());

    internal static string PullRequest(long id, int number, bool draft = false) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["id"] = id,
            ["number"] = number,
            ["title"] = $"Pull request {number}",
            ["html_url"] = $"https://github.com/octo/demo/pull/{number}",
            ["user"] = new { login = "bob" },
            ["head"] = new { @ref = $"feature-{number}", sha = "abc" },
            ["base"] = new { @ref = "main", sha = "def" },
            ["draft"] = draft,
            ["state"] = "open",
        });

    internal static string List(params string[] issues) => "[" + string.Join(",", issues) + "]";

    internal static Task<PollResult> Poll(
        ITriggerNode trigger, JsonElement? cursor = null, string parameters = """{ "owner": "octo", "repo": "demo" }""",
        IConnectionAccessor? connection = null) =>
        trigger.PollAsync(new TriggerContext(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, connection!), CancellationToken.None);
}
