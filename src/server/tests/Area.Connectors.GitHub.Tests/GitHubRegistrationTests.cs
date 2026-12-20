using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.GitHub;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub.Tests;

public class GitHubRegistrationTests
{
    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddGitHubConnector(new ConfigurationBuilder().Build());
        return services.BuildServiceProvider();
    }

    [Fact]
    public void The_service_the_two_triggers_and_the_reaction_are_registered()
    {
        using var provider = Build();

        var service = Assert.Single(provider.GetServices<ServiceInfo>());
        Assert.Equal(new ServiceInfo("github", "GitHub", AuthKind.OAuth2), service);

        var nodes = provider.GetServices<INodeType>().ToList();
        Assert.Equal(3, nodes.Count);

        var node = Assert.Single(nodes, n => n.Type == "github.new_issue");
        Assert.Equal("github", node.ServiceId);
        Assert.Equal(NodeKind.Trigger, node.Kind);
        Assert.Equal(TimeSpan.FromMinutes(1), ((ITriggerNode)node).DefaultPollInterval);

        var pulls = Assert.Single(nodes, n => n.Type == "github.new_pull_request");
        Assert.Equal("github", pulls.ServiceId);
        Assert.Equal(NodeKind.Trigger, pulls.Kind);
        Assert.Equal(TimeSpan.FromMinutes(1), ((ITriggerNode)pulls).DefaultPollInterval);

        var reaction = Assert.Single(nodes, n => n.Type == "github.comment_issue");
        Assert.Equal("github", reaction.ServiceId);
        Assert.Equal(NodeKind.Reaction, reaction.Kind);
    }

    [Theory]
    [InlineData("""{ "repo": "demo" }""", "owner")]
    [InlineData("""{ "owner": "octo" }""", "repo")]
    [InlineData("""{ "owner": "", "repo": "demo" }""", "owner")]
    [InlineData("""{ "owner": "octo", "repo": "   " }""", "repo")]
    [InlineData("""{ "owner": "octo", "repo": ".." }""", "repo")]
    [InlineData("""{ "owner": "octo", "repo": "a/b" }""", "repo")]
    public void A_missing_blank_or_malformed_parameter_is_rejected(string parameters, string path)
    {
        using var provider = Build();

        var triggers = provider.GetServices<INodeType>().Where(n => n.Kind == NodeKind.Trigger).ToList();

        Assert.Equal(2, triggers.Count);
        Assert.All(triggers, node => Assert.Contains(node.Validate(JsonDocument.Parse(parameters).RootElement), e => e.Path == path));
    }

    [Theory]
    [InlineData("github.new_issue")]
    [InlineData("github.new_pull_request")]
    public void Owner_and_repo_are_accepted(string type)
    {
        using var provider = Build();
        var node = provider.GetServices<INodeType>().Single(n => n.Type == type);

        Assert.Empty(node.Validate(JsonDocument.Parse("""{ "owner": "EpitechPGE3-2026", "repo": "area.web_v2" }""").RootElement));
    }
}
