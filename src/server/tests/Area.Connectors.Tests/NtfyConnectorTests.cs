using Area.Abstractions;
using Area.Connectors.Ntfy;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Tests;

public class NtfyConnectorTests
{
    [Theory]
    [InlineData(null, "https://ntfy.sh/")]
    [InlineData("", "https://ntfy.sh/")]
    [InlineData("  ", "https://ntfy.sh/")]
    [InlineData("https://ntfy.example.org", "https://ntfy.example.org/")]
    [InlineData("http://192.168.1.10:8081/ntfy/", "http://192.168.1.10:8081/ntfy/")]
    public void The_server_defaults_to_ntfy_sh_and_ends_with_a_slash(string? server, string expected)
    {
        var services = new ServiceCollection().AddNtfyConnector(server);

        var client = Assert.Single(services, d => d.ServiceType == typeof(HttpClient) && d.IsKeyedService);
        var http = (HttpClient)client.KeyedImplementationFactory!(null!, client.ServiceKey);
        Assert.Equal(expected, http.BaseAddress!.ToString());
    }

    [Fact]
    public void The_service_needs_no_authentication_and_both_reactions_are_registered()
    {
        var services = new ServiceCollection().AddNtfyConnector();

        var info = Assert.IsType<ServiceInfo>(
            Assert.Single(services, d => d.ServiceType == typeof(ServiceInfo)).ImplementationInstance);
        Assert.Equal(("ntfy", AuthKind.None), (info.Id, info.Auth));
        Assert.Equal(
            [typeof(SendNotificationReaction), typeof(SendPriorityNotificationReaction)],
            services.Where(d => d.ServiceType == typeof(INodeType)).Select(d => d.ImplementationType));
    }

    [Theory]
    [InlineData("ntfy.sh")]
    [InlineData("ftp://ntfy.example.org")]
    [InlineData("https://user:pass@ntfy.example.org")]
    public void A_server_that_is_not_an_http_url_stops_the_boot_without_echoing_it(string server)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddNtfyConnector(server));

        Assert.DoesNotContain("pass", error.Message);
        Assert.Contains("NTFY_SERVER", error.Message);
    }
}
