using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Discord;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Discord.Tests;

public class DiscordRegistrationTests
{
    private static INodeType Node()
    {
        var services = new ServiceCollection();
        services.AddDiscordConnector();
        return services.BuildServiceProvider().GetServices<INodeType>().Single();
    }

    [Fact]
    public void The_service_and_the_reaction_are_registered()
    {
        var services = new ServiceCollection();
        services.AddDiscordConnector();
        using var provider = services.BuildServiceProvider();

        Assert.Equal(new ServiceInfo("discord", "Discord", AuthKind.WebhookUrl), Assert.Single(provider.GetServices<ServiceInfo>()));

        var node = Assert.Single(provider.GetServices<INodeType>());
        Assert.Equal("discord.send_webhook_message", node.Type);
        Assert.Equal("discord", node.ServiceId);
        Assert.Equal(NodeKind.Reaction, node.Kind);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "content": "" }""")]
    [InlineData("""{ "content": "   " }""")]
    [InlineData("""{ "content": null }""")]
    public void A_missing_or_blank_content_is_rejected(string parameters)
    {
        var errors = Node().Validate(JsonDocument.Parse(parameters).RootElement);

        Assert.Contains(errors, e => e.Path == "content");
    }

    [Fact]
    public void Content_is_limited_to_2000_characters()
    {
        var node = Node();

        Assert.Empty(node.Validate(JsonDocument.Parse($$"""{ "content": "{{new string('a', 2000)}}" }""").RootElement));
        Assert.Contains(node.Validate(JsonDocument.Parse($$"""{ "content": "{{new string('a', 2001)}}" }""").RootElement), e => e.Path == "content");
    }
}
