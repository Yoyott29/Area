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
    public void The_service_and_the_trigger_are_registered()
    {
        using var provider = Build();

        var service = Assert.Single(provider.GetServices<ServiceInfo>());
        Assert.Equal(new ServiceInfo("github", "GitHub", AuthKind.OAuth2), service);

        var node = Assert.Single(provider.GetServices<INodeType>());
        Assert.Equal("github.new_issue", node.Type);
        Assert.Equal("github", node.ServiceId);
        Assert.Equal(NodeKind.Trigger, node.Kind);
        Assert.Equal(TimeSpan.FromMinutes(1), ((ITriggerNode)node).DefaultPollInterval);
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
        var node = provider.GetServices<INodeType>().Single();

        var errors = node.Validate(JsonDocument.Parse(parameters).RootElement);

        Assert.Contains(errors, e => e.Path == path);
    }

    [Fact]
    public void Owner_and_repo_are_accepted()
    {
        using var provider = Build();
        var node = provider.GetServices<INodeType>().Single();

        Assert.Empty(node.Validate(JsonDocument.Parse("""{ "owner": "EpitechPGE3-2026", "repo": "area.web_v2" }""").RootElement));
    }
}
