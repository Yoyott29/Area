using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Discord;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Discord.Tests;

public class DiscordRegistrationTests
{
    private static INodeType Node(string type = "discord.send_webhook_message")
    {
        var services = new ServiceCollection();
        services.AddDiscordConnector();
        return services.BuildServiceProvider().GetServices<INodeType>().Single(n => n.Type == type);
    }

    [Fact]
    public void The_service_and_the_two_reactions_are_registered()
    {
        var services = new ServiceCollection();
        services.AddDiscordConnector();
        using var provider = services.BuildServiceProvider();

        Assert.Equal(new ServiceInfo("discord", "Discord", AuthKind.WebhookUrl), Assert.Single(provider.GetServices<ServiceInfo>()));

        var nodes = provider.GetServices<INodeType>().ToList();
        Assert.Equal(["discord.send_webhook_message", "discord.send_embed_message"], nodes.Select(n => n.Type));
        Assert.All(nodes, node =>
        {
            Assert.Equal("discord", node.ServiceId);
            Assert.Equal(NodeKind.Reaction, node.Kind);
        });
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

    [Fact]
    public void Webhook_url_is_optional_and_content_is_required()
    {
        var properties = Node().ParametersType.GetProperties();
        bool IsRequired(string name) =>
            properties.Single(p => p.Name == name).IsDefined(typeof(System.ComponentModel.DataAnnotations.RequiredAttribute), false);

        Assert.True(IsRequired("Content"));
        Assert.False(IsRequired("WebhookUrl"));
        Assert.Empty(Node().Validate(JsonDocument.Parse("""{ "content": "hi" }""").RootElement));
        Assert.Empty(Node().Validate(JsonDocument.Parse("""{ "content": "hi", "webhook_url": "https://discord.com/api/webhooks/1/x" }""").RootElement));
    }

    [Theory]
    [InlineData("{}", "title")]
    [InlineData("""{ "title": "   " }""", "title")]
    [InlineData("""{ "title": "ok", "url": "javascript:alert(1)" }""", "url")]
    [InlineData("""{ "title": "ok", "url": "https://example.org/a b" }""", "url")]
    [InlineData("""{ "title": "ok", "color": -1 }""", "color")]
    [InlineData("""{ "title": "ok", "color": 16777216 }""", "color")]
    public void An_embed_without_a_title_or_with_a_bad_url_or_colour_is_rejected(string parameters, string path)
    {
        var errors = Node("discord.send_embed_message").Validate(JsonDocument.Parse(parameters).RootElement);

        Assert.Contains(errors, e => e.Path == path);
    }

    [Fact]
    public void An_embed_keeps_discord_limits_on_title_and_description()
    {
        var node = Node("discord.send_embed_message");

        Assert.Empty(node.Validate(JsonDocument.Parse(
            $$"""{ "title": "{{new string('a', 256)}}", "description": "{{new string('b', 4096)}}" }""").RootElement));
        Assert.Contains(node.Validate(JsonDocument.Parse($$"""{ "title": "{{new string('a', 257)}}" }""").RootElement), e => e.Path == "title");
        Assert.Contains(
            node.Validate(JsonDocument.Parse($$"""{ "title": "ok", "description": "{{new string('b', 4097)}}" }""").RootElement),
            e => e.Path == "description");
    }

    [Fact]
    public void An_embed_needs_only_a_title()
    {
        var node = Node("discord.send_embed_message");

        Assert.Empty(node.Validate(JsonDocument.Parse("""{ "title": "Deploy finished" }""").RootElement));
        Assert.Empty(node.Validate(JsonDocument.Parse(
            """{ "title": "Deploy", "description": "All green", "url": "https://example.org/run/1", "color": 3066993 }""").RootElement));
    }
}
