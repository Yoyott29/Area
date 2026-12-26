using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.Slack;

namespace Area.Connectors.Tests;

public class SlackPostMessageTests
{
    private const string ChannelId = "C0123456789";

    private static FakeSlack Accepting(string? permalink = null) =>
        new(_ => FakeSlack.Posted(ChannelId, "1700000000.000200", permalink));

    private static Task<JsonObject> Post(IHttpClientFactory slack, string parameters, IConnectionAccessor? connection = null) =>
        new PostMessageReaction(slack).ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "run-1/step-1", JsonDocument.Parse(parameters).RootElement, connection ?? new Connected("xoxb-stored")),
            CancellationToken.None);

    [Fact]
    public async Task A_message_is_posted_with_one_signed_json_call()
    {
        var slack = Accepting();

        var output = await Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "Build \"42\" passed ü\nnext line" }""");

        Assert.Equal(ChannelId, (string?)output["channel_id"]);
        Assert.Equal("1700000000.000200", (string?)output["message_ts"]);

        var request = Assert.Single(slack.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://slack.com/api/chat.postMessage", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer xoxb-stored", request.Authorization);
        Assert.Equal("application/json", request.ContentType);
        Assert.Equal(ChannelId, request.Json.GetProperty("channel").GetString());
        Assert.Equal("Build \"42\" passed ü\nnext line", request.Json.GetProperty("text").GetString());
        Assert.False(request.Json.TryGetProperty("thread_ts", out _));
    }

    [Fact]
    public async Task A_reply_carries_the_thread_and_keeps_the_channel()
    {
        var slack = Accepting();

        var output = await Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "re", "thread_ts": "1700000000.000100" }""");

        Assert.Equal("1700000000.000100", Assert.Single(slack.Requests).Json.GetProperty("thread_ts").GetString());
        Assert.Equal(ChannelId, (string?)output["channel_id"]);
    }

    [Fact]
    public async Task An_empty_thread_ts_counts_as_not_set()
    {
        var slack = Accepting();

        await Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi", "thread_ts": "" }""");

        Assert.False(Assert.Single(slack.Requests).Json.TryGetProperty("thread_ts", out _));
    }

    [Fact]
    public async Task The_permalink_is_null_when_Slack_returns_none_and_kept_when_it_does()
    {
        var without = await Post(Accepting(), $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""");
        var with = await Post(Accepting("https://example.slack.com/archives/C0123456789/p1700000000000200"), $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""");

        Assert.Null((string?)without["permalink"]);
        Assert.Equal("https://example.slack.com/archives/C0123456789/p1700000000000200", (string?)with["permalink"]);
    }

    [Fact]
    public async Task The_channel_in_the_answer_wins_and_a_missing_one_falls_back_to_the_request()
    {
        var moved = new FakeSlack(_ => FakeSlack.Json("""{ "ok": true, "channel": "C0999999999", "ts": "1700000000.000200" }"""));
        var silent = new FakeSlack(_ => FakeSlack.Json("""{ "ok": true, "ts": "1700000000.000200" }"""));
        var parameters = $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""";

        Assert.Equal("C0999999999", (string?)(await Post(moved, parameters))["channel_id"]);
        Assert.Equal(ChannelId, (string?)(await Post(silent, parameters))["channel_id"]);
    }

    [Theory]
    [InlineData("""{ "channel_id": "C0123456789", "text": "hi" }""")]
    [InlineData("""{ "channel_id": "G0123456789", "text": "hi", "thread_ts": "1700000000.000100" }""")]
    public void Good_parameters_are_accepted(string parameters)
    {
        Assert.Empty(new PostMessageReaction(Accepting()).Validate(JsonDocument.Parse(parameters).RootElement));
    }

    [Fact]
    public void A_text_of_three_thousand_characters_is_accepted_and_one_more_is_not()
    {
        var reaction = new PostMessageReaction(Accepting());

        Assert.Empty(reaction.Validate(JsonDocument.Parse($$"""{ "channel_id": "{{ChannelId}}", "text": "{{new string('a', 3000)}}" }""").RootElement));

        var error = Assert.Single(reaction.Validate(JsonDocument.Parse($$"""{ "channel_id": "{{ChannelId}}", "text": "{{new string('a', 3001)}}" }""").RootElement));
        Assert.Equal("text", error.Path);
        Assert.Equal(ValidationCodes.OutOfRange, error.Code);
    }

    [Theory]
    [InlineData("""{ "text": "hi" }""", "channel_id", ValidationCodes.MissingField)]
    [InlineData("""{ "channel_id": "general", "text": "hi" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "C0123456789" }""", "text", ValidationCodes.MissingField)]
    [InlineData("""{ "channel_id": "C0123456789", "text": "" }""", "text", ValidationCodes.EmptyValue)]
    [InlineData("""{ "channel_id": "C0123456789", "text": "   " }""", "text", ValidationCodes.EmptyValue)]
    [InlineData("""{ "channel_id": "C0123456789", "text": "hi", "thread_ts": "1700000000" }""", "thread_ts", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "C0123456789", "text": "hi", "thread_ts": "1700000000.0001" }""", "thread_ts", ValidationCodes.BadFormat)]
    public void Bad_parameters_are_rejected_at_save_time(string parameters, string path, string code)
    {
        var error = Assert.Single(new PostMessageReaction(Accepting()).Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Parameters_that_turn_out_wrong_at_run_time_fail_permanently_and_call_nothing()
    {
        var slack = Accepting();

        // A {{ reference }} resolved to a channel name, say.
        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Post(slack, """{ "channel_id": "general", "text": "hi" }"""));

        Assert.Equal(ValidationCodes.InvalidParams, error.Code);
        Assert.Empty(slack.Requests);
    }

    [Fact]
    public async Task Without_a_connection_the_reaction_fails_permanently_and_calls_nothing()
    {
        var slack = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""", new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(slack.Requests);
    }

    [Fact]
    public async Task A_blank_token_is_the_same_permanent_failure()
    {
        var slack = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""", new Connected("")));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(slack.Requests);
    }

    [Fact]
    public async Task A_provider_that_is_down_stays_transient()
    {
        var slack = Accepting();

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }""", new ProviderDown()));

        Assert.Empty(slack.Requests);
    }

    // Slack says 200 OK and puts the failure in the body: the post must not look like it worked.
    [Theory]
    [InlineData("invalid_auth", "slack_unauthorized", "Connect Slack again")]
    [InlineData("token_revoked", "slack_unauthorized", "Connect Slack again")]
    [InlineData("account_inactive", "slack_unauthorized", "Connect Slack again")]
    [InlineData("missing_scope", "slack_missing_scope", "connect Slack again with that scope")]
    [InlineData("channel_not_found", "slack_channel_not_found", "channel_id")]
    [InlineData("not_in_channel", "slack_not_in_channel", "channel_id")]
    [InlineData("thread_not_found", "slack_thread_not_found", "thread_ts")]
    [InlineData("msg_too_long", "slack_rejected", "msg_too_long")]
    public async Task An_ok_false_answer_with_a_200_status_fails_permanently(string error, string code, string advice)
    {
        var slack = new FakeSlack(_ => FakeSlack.Error(error, HttpStatusCode.OK));

        var failure = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));

        Assert.Equal(code, failure.Code);
        Assert.Contains(error, failure.Message);
        Assert.Contains(advice, failure.Message);
    }

    [Theory]
    [InlineData("ratelimited", HttpStatusCode.OK)]
    [InlineData("ratelimited", HttpStatusCode.TooManyRequests)]
    [InlineData("internal_error", HttpStatusCode.OK)]
    [InlineData("service_unavailable", HttpStatusCode.OK)]
    public async Task Slack_trouble_is_transient_whatever_the_status(string error, HttpStatusCode status)
    {
        var slack = new FakeSlack(_ => FakeSlack.Error(error, status));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));
    }

    [Fact]
    public async Task A_429_keeps_retry_after()
    {
        var slack = new FakeSlack(_ =>
        {
            var response = FakeSlack.Error("ratelimited", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));

        Assert.Equal(TimeSpan.FromSeconds(1), error.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Server_errors_are_transient(HttpStatusCode status)
    {
        var slack = new FakeSlack(_ => FakeSlack.Json("<html>gateway</html>", status));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));
    }

    [Fact]
    public async Task An_unreachable_server_is_transient()
    {
        var slack = new FakeSlack(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));
    }

    [Theory]
    [InlineData("<html>oops</html>")]
    [InlineData("""{ "channel": "C0123456789", "ts": "1700000000.000200" }""")]
    [InlineData("""{ "ok": true, "channel": "C0123456789" }""")]
    public async Task An_answer_that_is_not_the_expected_json_is_transient(string body)
    {
        var slack = new FakeSlack(_ => FakeSlack.Json(body));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Post(slack, $$"""{ "channel_id": "{{ChannelId}}", "text": "hi" }"""));
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var reaction = new PostMessageReaction(Accepting());

        Assert.Equal("slack.post_message", reaction.Type);
        Assert.Equal("slack", reaction.ServiceId);
        Assert.Equal(NodeKind.Reaction, reaction.Kind);
    }
}
