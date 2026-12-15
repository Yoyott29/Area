using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.Discord;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Discord.Tests;

public class SendEmbedMessageTests
{
    private const string Webhook = "https://discord.com/api/webhooks/123/secret-token";

    private sealed class FixedConnection(string url) : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult(url);
    }

    private sealed class MissingConnection : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
            throw new PermanentNodeException("not_connected", "The area has no connection for this service.");
    }

    private static IReactionNode Create(FakeHandler handler)
    {
        var services = new ServiceCollection();
        services.AddDiscordConnector();
        services.AddHttpClient(DiscordConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<INodeType>().OfType<SendEmbedMessageReaction>().Single();
    }

    private static Task<JsonObject> Run(IReactionNode node, string parameters, IConnectionAccessor? connection = null) =>
        node.ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "step-1", JsonDocument.Parse(parameters).RootElement, connection ?? new FixedConnection(Webhook)),
            CancellationToken.None);

    [Fact]
    public async Task Posts_one_embed_with_every_field_given_to_the_webhook_of_the_connection()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler),
            """{ "title": "Deploy finished", "description": "All green", "url": "https://example.org/run/1", "color": 3066993 }""");

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(Webhook, sent.Uri.ToString());
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal(
            """{"embeds":[{"title":"Deploy finished","description":"All green","url":"https://example.org/run/1","color":3066993}]}""",
            sent.Body);
    }

    [Fact]
    public async Task Fields_left_out_are_not_sent_as_null()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler), """{ "title": "Deploy finished" }""");

        Assert.Equal("""{"embeds":[{"title":"Deploy finished"}]}""", Assert.Single(handler.Sent).Body);
    }

    [Fact]
    public async Task Returns_the_title_so_the_run_history_shows_it()
    {
        var output = await Run(Create(new FakeHandler(HttpStatusCode.NoContent)), """{ "title": "Deploy finished" }""");

        Assert.Equal(["title"], output.Select(p => p.Key));
        Assert.Equal("Deploy finished", (string?)output["title"]);
    }

    [Fact]
    public async Task Without_a_connection_the_webhook_url_parameter_is_used()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler), $$"""{ "title": "hi", "webhook_url": "{{Webhook}}" }""", new MissingConnection());

        Assert.Equal(Webhook, Assert.Single(handler.Sent).Uri.ToString());
    }

    [Fact]
    public async Task A_refused_embed_is_permanent_and_does_not_leak_the_webhook()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() =>
            Run(Create(new FakeHandler(HttpStatusCode.BadRequest)), """{ "title": "hi" }"""));

        Assert.Equal("webhook_rejected", error.Code);
        Assert.DoesNotContain("secret-token", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task A_rate_limit_or_a_server_error_is_transient(HttpStatusCode status)
    {
        await Assert.ThrowsAsync<TransientNodeException>(() => Run(Create(new FakeHandler(status)), """{ "title": "hi" }"""));
    }

    [Fact]
    public async Task A_bad_colour_given_at_run_time_fails_before_anything_is_sent()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(Create(handler), """{ "title": "hi", "color": 99999999 }"""));

        Assert.Equal(ValidationCodes.InvalidParams, error.Code);
        Assert.Empty(handler.Sent);
    }
}
