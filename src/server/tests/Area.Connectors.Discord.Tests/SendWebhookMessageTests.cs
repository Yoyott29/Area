using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Discord;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Discord.Tests;

public class SendWebhookMessageTests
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
        return services.BuildServiceProvider().GetServices<INodeType>().OfType<SendWebhookMessageReaction>().Single();
    }

    private static Task<System.Text.Json.Nodes.JsonObject> Run(
        IReactionNode node, string parameters = """{ "content": "New urgent issue" }""", string webhook = Webhook) =>
        Run(node, parameters, new FixedConnection(webhook));

    private static Task<System.Text.Json.Nodes.JsonObject> Run(IReactionNode node, string parameters, IConnectionAccessor connection) =>
        node.ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "step-1", JsonDocument.Parse(parameters).RootElement, connection),
            CancellationToken.None);

    [Fact]
    public async Task Posts_the_content_as_a_json_body_to_the_webhook_of_the_connection()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler));

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(Webhook, sent.Uri.ToString());
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal("""{"content":"New urgent issue"}""", sent.Body);
    }

    [Fact]
    public async Task The_url_comes_from_the_accessor_and_a_url_parameter_is_ignored()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler), """{ "content": "hi", "url": "https://evil.example/hook" }""", "https://discord.com/api/webhooks/9/abc");

        Assert.Equal("https://discord.com/api/webhooks/9/abc", Assert.Single(handler.Sent).Uri.ToString());
    }

    [Fact]
    public async Task Returns_what_was_sent_so_the_run_history_shows_it()
    {
        var output = await Run(Create(new FakeHandler(HttpStatusCode.NoContent)));

        Assert.Equal("New urgent issue", (string?)output["content"]);
    }

    [Fact]
    public async Task A_success_with_a_body_is_not_parsed()
    {
        var output = await Run(Create(new FakeHandler(HttpStatusCode.OK, "not json at all")));

        Assert.Equal("New urgent issue", (string?)output["content"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task A_client_error_is_permanent(HttpStatusCode status)
    {
        var node = Create(new FakeHandler(status));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(node));
        Assert.Equal("webhook_rejected", error.Code);
        Assert.DoesNotContain("secret-token", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_rate_limit_or_a_server_error_is_transient(HttpStatusCode status)
    {
        var node = Create(new FakeHandler(status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Fact]
    public async Task The_retry_after_of_a_429_is_given_to_the_engine()
    {
        var node = Create(new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return response;
        }));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
        Assert.Equal(TimeSpan.FromSeconds(7), error.RetryAfter);
    }

    [Fact]
    public async Task A_network_failure_is_transient()
    {
        var node = Create(new FakeHandler(_ => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Theory]
    [InlineData("http://discord.com/api/webhooks/1/x")]
    [InlineData("not a url")]
    [InlineData("")]
    public async Task A_webhook_that_is_not_an_https_url_is_permanent_and_nothing_is_sent(string webhook)
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Assert.ThrowsAsync<PermanentNodeException>(() => Run(Create(handler), webhook: webhook));

        Assert.Empty(handler.Sent);
    }

    [Fact]
    public async Task The_connection_wins_over_the_webhook_url_parameter()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        await Run(Create(handler), """{ "content": "hi", "webhook_url": "https://other.example/hook" }""", Webhook);

        Assert.Equal("discord.com", Assert.Single(handler.Sent).Uri.Host);
    }

    [Fact]
    public async Task Without_a_connection_the_webhook_url_parameter_is_used()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        var output = await Run(Create(handler), $$"""{ "content": "hi", "webhook_url": "{{Webhook}}" }""", new MissingConnection());

        Assert.Equal(Webhook, Assert.Single(handler.Sent).Uri.ToString());
        Assert.Equal(["content"], output.Select(p => p.Key));
    }

    [Fact]
    public async Task Without_a_connection_a_plain_http_parameter_is_refused()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() =>
            Run(Create(handler), """{ "content": "hi", "webhook_url": "http://discord.com/api/webhooks/1/secret-token" }""", new MissingConnection()));

        Assert.Equal("invalid_webhook", error.Code);
        Assert.DoesNotContain("secret-token", error.Message);
        Assert.Empty(handler.Sent);
    }

    [Fact]
    public async Task Without_a_connection_or_a_parameter_the_step_fails_permanently()
    {
        var handler = new FakeHandler(HttpStatusCode.NoContent);

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() =>
            Run(Create(handler), """{ "content": "hi" }""", new MissingConnection()));

        Assert.Equal("invalid_webhook", error.Code);
        Assert.DoesNotContain("://", error.Message);
        Assert.DoesNotContain("webhooks/", error.Message);
        Assert.DoesNotContain("discord.com", error.Message);
        Assert.Empty(handler.Sent);
    }
}
