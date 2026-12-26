using System.ComponentModel;
using Area.Abstractions;
using Area.Connectors.GitLab;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Tests;

public class GitLabConnectorTests
{
    private static ServiceProvider Build(params (string Key, string? Value)[] settings) =>
        new ServiceCollection()
            .AddGitLabConnector(new ConfigurationBuilder()
                .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
                .Build())
            .BuildServiceProvider();

    private static IEnumerable<string> Keys(Type type) => type.GetProperties().Select(p => NodeJson.ToKey(p.Name));

    // ----- registration ---------------------------------------------------------------------------------------

    [Fact]
    public void The_connector_registers_one_oauth2_service_and_its_two_node_types_and_no_deployment_credential()
    {
        using var provider = Build();

        var service = Assert.Single(provider.GetServices<ServiceInfo>());
        Assert.Equal(new ServiceInfo("gitlab", "GitLab", AuthKind.OAuth2), service);
        Assert.Equal(
            ["gitlab.comment_on_issue", "gitlab.new_issue"],
            provider.GetServices<INodeType>().Select(node => node.Type).Order());
        Assert.Empty(provider.GetServices<DeploymentCredential>());
    }

    [Fact]
    public void The_trigger_is_a_trigger_polled_every_minute_and_the_reaction_is_a_reaction()
    {
        using var provider = Build();
        var nodes = provider.GetServices<INodeType>().ToList();

        var trigger = Assert.Single(nodes, n => n.Type == "gitlab.new_issue");
        Assert.Equal("gitlab", trigger.ServiceId);
        Assert.Equal(NodeKind.Trigger, trigger.Kind);
        Assert.Equal(TimeSpan.FromMinutes(1), ((ITriggerNode)trigger).DefaultPollInterval);

        var reaction = Assert.Single(nodes, n => n.Type == "gitlab.comment_on_issue");
        Assert.Equal("gitlab", reaction.ServiceId);
        Assert.Equal(NodeKind.Reaction, reaction.Kind);
    }

    [Fact]
    public void The_nodes_publish_the_parameters_and_outputs_the_workflows_refer_to()
    {
        using var provider = Build();
        var nodes = provider.GetServices<INodeType>().ToList();
        var trigger = Assert.Single(nodes, n => n.Type == "gitlab.new_issue");
        var reaction = Assert.Single(nodes, n => n.Type == "gitlab.comment_on_issue");

        Assert.Equal(["max_issues", "project"], Keys(trigger.ParametersType).Order());
        Assert.Equal(
            ["author", "created_at", "issue_iid", "project", "title", "url"],
            Keys(trigger.OutputType).Order());
        Assert.Equal(["body", "issue_iid", "project"], Keys(reaction.ParametersType).Order());
        Assert.Equal(["note_id"], Keys(reaction.OutputType));
    }

    [Fact]
    public void Every_parameter_and_output_of_both_nodes_carries_its_description()
    {
        using var provider = Build();
        var nodes = provider.GetServices<INodeType>().ToList();

        var properties = nodes.SelectMany(n => new[] { n.ParametersType, n.OutputType }).SelectMany(t => t.GetProperties()).ToList();

        Assert.Equal(12, properties.Count);
        Assert.All(properties, property =>
        {
            var description = Assert.Single(property.GetCustomAttributes(typeof(DescriptionAttribute), inherit: true));
            Assert.False(string.IsNullOrWhiteSpace(((DescriptionAttribute)description).Description), property.Name);
        });
    }

    [Fact]
    public void Both_nodes_describe_themselves()
    {
        using var provider = Build();

        Assert.All(provider.GetServices<INodeType>(), node => Assert.False(string.IsNullOrWhiteSpace(node.Description), node.Type));
    }

    // ----- the instance ---------------------------------------------------------------------------------------

    [Fact]
    public void Without_GITLAB_BASE_URL_the_instance_is_gitlab_com()
    {
        using var provider = Build();

        Assert.Equal("https://gitlab.com", provider.GetRequiredService<GitLabOptions>().BaseUrl);
    }

    [Fact]
    public void An_empty_GITLAB_BASE_URL_is_gitlab_com_too()
    {
        using var provider = Build(("GITLAB_BASE_URL", ""));

        Assert.Equal("https://gitlab.com", provider.GetRequiredService<GitLabOptions>().BaseUrl);
    }

    [Fact]
    public void GITLAB_BASE_URL_names_a_self_managed_instance_and_loses_its_trailing_slash()
    {
        using var provider = Build(("GITLAB_BASE_URL", " https://git.example.com/gitlab/ "));

        Assert.Equal("https://git.example.com/gitlab", provider.GetRequiredService<GitLabOptions>().BaseUrl);
    }

    [Theory]
    [InlineData("git.example.com")]
    [InlineData("ftp://git.example.com")]
    [InlineData("https://user@git.example.com")]
    [InlineData("https://git.example.com?x=1")]
    [InlineData("https://git.example.com/#top")]
    public void A_base_URL_that_is_not_a_plain_http_or_https_address_stops_the_start_without_being_echoed(string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new GitLabOptions(value));

        Assert.Contains("GITLAB_BASE_URL", error.Message);
        Assert.DoesNotContain(value, error.Message);
    }
}
