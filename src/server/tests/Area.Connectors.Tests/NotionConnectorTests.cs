using Area.Abstractions;
using Area.Connectors.Notion;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Tests;

public class NotionConnectorTests
{
    [Fact]
    public void The_connector_registers_an_oauth2_service_with_its_two_nodes_and_no_deployment_credential()
    {
        using var provider = new ServiceCollection().AddNotionConnector().BuildServiceProvider();

        var service = Assert.Single(provider.GetServices<ServiceInfo>());
        Assert.Equal(new ServiceInfo("notion", "Notion", AuthKind.OAuth2), service);
        Assert.Equal(
            ["notion.create_page", "notion.new_page"],
            provider.GetServices<INodeType>().Select(node => node.Type).Order());
        Assert.Empty(provider.GetServices<DeploymentCredential>());
    }
}
