using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.GitHub;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub.Tests;

/// <summary>Builds the trigger through the real registration, with a fake handler behind the HttpClient.</summary>
internal static class Host
{
    internal static NewIssueTrigger Create(FakeHandler handler, string? token = null)
    {
        var settings = new Dictionary<string, string?> { ["GITHUB_TOKEN"] = token };
        var services = new ServiceCollection();
        services.AddGitHubConnector(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddHttpClient(GitHubConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<INodeType>().OfType<NewIssueTrigger>().Single();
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

    internal static string List(params string[] issues) => "[" + string.Join(",", issues) + "]";

    internal static Task<PollResult> Poll(
        NewIssueTrigger trigger, JsonElement? cursor = null, string parameters = """{ "owner": "octo", "repo": "demo" }""",
        IConnectionAccessor? connection = null) =>
        trigger.PollAsync(new TriggerContext(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, connection!), CancellationToken.None);
}
