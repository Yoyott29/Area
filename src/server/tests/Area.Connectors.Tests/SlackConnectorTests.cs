using Area.Abstractions;
using Area.Connectors.Slack;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Tests;

public class SlackConnectorTests
{
    [Fact]
    public void The_connector_registers_an_oauth2_service_with_its_two_nodes_and_no_deployment_credential()
    {
        using var provider = new ServiceCollection().AddSlackConnector().BuildServiceProvider();

        var service = Assert.Single(provider.GetServices<ServiceInfo>());
        Assert.Equal(new ServiceInfo("slack", "Slack", AuthKind.OAuth2), service);
        Assert.Equal(
            ["slack.new_message", "slack.post_message"],
            provider.GetServices<INodeType>().Select(node => node.Type).Order());
        Assert.Empty(provider.GetServices<DeploymentCredential>());
    }

    [Fact]
    public void The_nodes_describe_their_parameters_and_outputs()
    {
        using var provider = new ServiceCollection().AddSlackConnector().BuildServiceProvider();

        var nodes = provider.GetServices<INodeType>().ToList();

        Assert.Equal(
            ["channel_id", "include_bots", "max_messages"],
            Keys(Assert.Single(nodes, n => n.Type == "slack.new_message").ParametersType).Order());
        Assert.Equal(
            ["channel_id", "message_ts", "posted_at", "text", "thread_ts", "user_id"],
            Keys(Assert.Single(nodes, n => n.Type == "slack.new_message").OutputType).Order());
        Assert.Equal(
            ["channel_id", "text", "thread_ts"],
            Keys(Assert.Single(nodes, n => n.Type == "slack.post_message").ParametersType).Order());
        Assert.Equal(
            ["channel_id", "message_ts", "permalink"],
            Keys(Assert.Single(nodes, n => n.Type == "slack.post_message").OutputType).Order());
        Assert.All(nodes.SelectMany(n => new[] { n.ParametersType, n.OutputType }).SelectMany(t => t.GetProperties()),
            property => Assert.NotEmpty(property.GetCustomAttributes(typeof(System.ComponentModel.DescriptionAttribute), inherit: true)));
    }

    private static IEnumerable<string> Keys(Type type) => type.GetProperties().Select(p => NodeJson.ToKey(p.Name));
}
