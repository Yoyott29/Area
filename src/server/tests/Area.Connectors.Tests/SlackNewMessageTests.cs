using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Slack;

namespace Area.Connectors.Tests;

public class SlackNewMessageTests
{
    private const string ChannelId = "C0123456789";

    private static TriggerContext Context(string parameters, JsonElement? cursor, IConnectionAccessor? connection = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, connection ?? new Connected("xoxb-stored"));

    private static Task<PollResult> Poll(IHttpClientFactory slack, JsonElement? cursor, string? parameters = null, IConnectionAccessor? connection = null) =>
        new NewMessageTrigger(slack).PollAsync(Context(parameters ?? $$"""{ "channel_id": "{{ChannelId}}" }""", cursor, connection), CancellationToken.None);

    private static IEnumerable<string> Keys(PollResult result) => result.Events.Select(e => e.Key);

    private static string NewestSeen(PollResult result) => result.NextCursor!.Value.GetProperty("newest_seen_ts").GetString()!;

    private static IEnumerable<string?> SeenTs(PollResult result) =>
        result.NextCursor!.Value.GetProperty("seen_ts").EnumerateArray().Select(e => e.GetString());

    [Fact]
    public async Task The_first_poll_fires_only_the_newest_message_and_remembers_everything_at_that_timestamp()
    {
        var channel = new FakeChannel();
        channel.Add("1700000000.000100");
        channel.Add("1700000003.000100");
        channel.Add("1700000005.000100");

        var first = await Poll(channel.Slack, cursor: null);

        Assert.Equal(["1700000005.000100"], Keys(first));
        Assert.Equal("1700000005.000100", NewestSeen(first));
        Assert.Equal(["1700000005.000100"], SeenTs(first));

        Assert.Empty((await Poll(channel.Slack, first.NextCursor)).Events);
    }

    [Fact]
    public async Task An_empty_channel_stores_an_empty_cursor_and_its_first_message_then_fires()
    {
        var channel = new FakeChannel();

        var first = await Poll(channel.Slack, cursor: null);
        Assert.Empty(first.Events);
        Assert.Equal("0", NewestSeen(first));
        Assert.Empty(SeenTs(first));

        channel.Add("1700000000.000100");
        Assert.Equal(["1700000000.000100"], Keys(await Poll(channel.Slack, first.NextCursor)));
    }

    [Fact]
    public async Task The_next_poll_fires_only_newer_messages_oldest_first_and_a_repeat_fires_nothing()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000000");
        var first = await Poll(channel.Slack, cursor: null);

        channel.Add("1700000003.000000");
        channel.Add("1700000002.000000");
        var second = await Poll(channel.Slack, first.NextCursor);
        Assert.Equal(["1700000002.000000", "1700000003.000000"], Keys(second));
        Assert.Equal("1700000003.000000", NewestSeen(second));
        Assert.Equal(["1700000003.000000"], SeenTs(second));

        Assert.Empty((await Poll(channel.Slack, second.NextCursor)).Events);
    }

    [Fact]
    public async Task A_message_at_the_newest_timestamp_that_the_cursor_does_not_list_fires_once()
    {
        var channel = new FakeChannel();
        channel.Add("1700000005.000100");
        // A cursor that stopped at that timestamp without listing the message there.
        var cursor = JsonDocument.Parse("""{ "newest_seen_ts": "1700000005.000100", "seen_ts": [] }""").RootElement;

        var first = await Poll(channel.Slack, cursor);

        Assert.Equal(["1700000005.000100"], Keys(first));
        Assert.Equal(["1700000005.000100"], SeenTs(first));
        Assert.Empty((await Poll(channel.Slack, first.NextCursor)).Events);
    }

    [Fact]
    public async Task A_message_at_a_seen_timestamp_is_not_fired_again_while_a_newer_one_is()
    {
        var channel = new FakeChannel();
        channel.Add("1700000005.000100");
        var seeded = await Poll(channel.Slack, cursor: null);

        channel.Add("1700000005.000200");
        var next = await Poll(channel.Slack, seeded.NextCursor);

        Assert.Equal(["1700000005.000200"], Keys(next));
        Assert.Equal(["1700000005.000200"], SeenTs(next));
    }

    [Fact]
    public async Task A_listed_timestamp_is_compared_as_a_number_not_as_the_text_Slack_sent()
    {
        var channel = new FakeChannel();
        channel.Add("1700000005.000100");
        // The same instant written without its trailing zeros.
        var cursor = JsonDocument.Parse("""{ "newest_seen_ts": "1700000005.0001", "seen_ts": ["1700000005.0001"] }""").RootElement;

        Assert.Empty((await Poll(channel.Slack, cursor)).Events);
    }

    [Fact]
    public async Task An_edited_message_keeps_its_timestamp_so_it_fires_nothing_again()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000000");
        var seeded = await Poll(channel.Slack, cursor: null);

        channel.Messages[0] = channel.Messages[0] with { Text = "edited" };

        Assert.Empty((await Poll(channel.Slack, seeded.NextCursor)).Events);
    }

    [Fact]
    public async Task Bot_messages_fire_nothing_by_default_but_still_move_the_cursor()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000000");
        var seeded = await Poll(channel.Slack, cursor: null);

        channel.Add("1700000003.000000", user: null, botId: "B01");
        channel.Add("1700000002.000000");
        var next = await Poll(channel.Slack, seeded.NextCursor);

        Assert.Equal(["1700000002.000000"], Keys(next));
        Assert.Equal("1700000003.000000", NewestSeen(next));
        Assert.Empty((await Poll(channel.Slack, next.NextCursor)).Events);
    }

    [Fact]
    public async Task A_bot_posting_as_a_user_is_still_a_bot()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000000");
        var seeded = await Poll(channel.Slack, cursor: null);

        // What chat.postMessage of an app leaves behind: the bot's own user id and its bot_id.
        channel.Add("1700000002.000000", user: "U0BOT", botId: "B01");

        Assert.Empty((await Poll(channel.Slack, seeded.NextCursor)).Events);
    }

    [Fact]
    public async Task Include_bots_fires_the_bot_messages_too()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000000");
        var parameters = $$"""{ "channel_id": "{{ChannelId}}", "include_bots": true }""";
        var seeded = await Poll(channel.Slack, cursor: null, parameters);

        channel.Add("1700000002.000000", user: null, botId: "B01", text: "from a bot");
        var next = await Poll(channel.Slack, seeded.NextCursor, parameters);

        var output = (NewMessageOutput)Assert.Single(next.Events).Output;
        Assert.Equal("from a bot", output.Text);
        Assert.Equal("", output.UserId);
    }

    [Fact]
    public async Task On_the_first_poll_a_newest_bot_message_is_skipped_and_the_newest_human_one_fires()
    {
        var channel = new FakeChannel();
        channel.Add("1700000003.000000", user: null, botId: "B01");
        channel.Add("1700000002.000000");

        var first = await Poll(channel.Slack, cursor: null);

        Assert.Equal(["1700000002.000000"], Keys(first));
        Assert.Equal("1700000003.000000", NewestSeen(first));
    }

    [Fact]
    public async Task The_output_carries_the_message_and_dates_it_from_the_decimal_timestamp()
    {
        var channel = new FakeChannel();
        channel.Add("1700000000.000100", user: "U0AAA", text: "hello <@U0BBB>", threadTs: "1700000000.000050");

        var @event = Assert.Single((await Poll(channel.Slack, cursor: null)).Events);
        var output = (NewMessageOutput)@event.Output;

        Assert.Equal("1700000000.000100", @event.Key);
        Assert.Equal(ChannelId, output.ChannelId);
        Assert.Equal("1700000000.000100", output.MessageTs);
        Assert.Equal("U0AAA", output.UserId);
        Assert.Equal("hello <@U0BBB>", output.Text);
        Assert.Equal("1700000000.000050", output.ThreadTs);
        // 1 700 000 000 seconds, not milliseconds: 2023-11-14 22:13:20 UTC.
        Assert.Equal("2023-11-14T22:13:20.000Z", output.PostedAt);
    }

    [Fact]
    public async Task A_message_outside_a_thread_publishes_no_thread_ts()
    {
        var channel = new FakeChannel();
        channel.Add("1700000000.500000");

        var output = (NewMessageOutput)Assert.Single((await Poll(channel.Slack, cursor: null)).Events).Output;

        Assert.Null(output.ThreadTs);
        Assert.Equal("2023-11-14T22:13:20.500Z", output.PostedAt);
    }

    [Fact]
    public async Task The_first_call_asks_for_the_newest_messages_signed_with_the_stored_token()
    {
        var channel = new FakeChannel();

        await Poll(channel.Slack, cursor: null, $$"""{ "channel_id": "{{ChannelId}}", "max_messages": 25 }""");

        var request = Assert.Single(channel.Slack.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"https://slack.com/api/conversations.history?channel={ChannelId}&limit=25", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer xoxb-stored", request.Authorization);
    }

    [Fact]
    public async Task Later_calls_ask_from_the_cursor_on_and_include_it()
    {
        var channel = new FakeChannel();
        channel.Add("1700000001.000100");
        var seeded = await Poll(channel.Slack, cursor: null);

        await Poll(channel.Slack, seeded.NextCursor);

        var request = channel.Slack.Requests[^1];
        Assert.Equal("1700000001.000100", request.Query("oldest"));
        Assert.Equal("true", request.Query("inclusive"));
        Assert.Equal("10", request.Query("limit"));
    }

    [Fact]
    public void The_trigger_polls_every_minute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), new NewMessageTrigger(new FakeChannel().Slack).DefaultPollInterval);
    }

    [Theory]
    [InlineData("""{ "channel_id": "C0123456789" }""")]
    [InlineData("""{ "channel_id": "G0123456789AB", "max_messages": 50, "include_bots": true }""")]
    [InlineData("""{ "channel_id": "D01234567", "max_messages": 1 }""")]
    public void A_channel_id_of_any_kind_is_accepted(string parameters)
    {
        var trigger = new NewMessageTrigger(new FakeChannel().Slack);

        Assert.Empty(trigger.Validate(JsonDocument.Parse(parameters).RootElement));
    }

    [Theory]
    [InlineData("{}", "channel_id", ValidationCodes.MissingField)]
    [InlineData("""{ "channel_id": "general" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "#general" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "c0123456789" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "C0123" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "X0123456789" }""", "channel_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "channel_id": "C0123456789", "max_messages": 0 }""", "max_messages", ValidationCodes.OutOfRange)]
    [InlineData("""{ "channel_id": "C0123456789", "max_messages": 51 }""", "max_messages", ValidationCodes.OutOfRange)]
    public void Bad_parameters_are_rejected_at_save_time(string parameters, string path, string code)
    {
        var trigger = new NewMessageTrigger(new FakeChannel().Slack);

        var error = Assert.Single(trigger.Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Without_a_connection_the_poll_fails_permanently_and_calls_nothing()
    {
        var channel = new FakeChannel();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(channel.Slack, cursor: null, connection: new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(channel.Slack.Requests);
    }

    [Fact]
    public async Task A_blank_token_is_the_same_permanent_failure()
    {
        var channel = new FakeChannel();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(channel.Slack, cursor: null, connection: new Connected("  ")));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(channel.Slack.Requests);
    }

    [Fact]
    public async Task A_provider_that_is_down_stays_transient_instead_of_failing_the_run()
    {
        var channel = new FakeChannel();

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Poll(channel.Slack, cursor: null, connection: new ProviderDown()));

        Assert.Empty(channel.Slack.Requests);
    }

    // Slack says 200 OK and puts the failure in the body: each of these must fail the step, whatever the status.
    [Theory]
    [InlineData("invalid_auth", "slack_unauthorized", "Connect Slack again")]
    [InlineData("not_authed", "slack_unauthorized", "Connect Slack again")]
    [InlineData("token_revoked", "slack_unauthorized", "Connect Slack again")]
    [InlineData("account_inactive", "slack_unauthorized", "Connect Slack again")]
    [InlineData("missing_scope", "slack_missing_scope", "connect Slack again with that scope")]
    [InlineData("channel_not_found", "slack_channel_not_found", "channel_id")]
    [InlineData("not_in_channel", "slack_not_in_channel", "channel_id")]
    [InlineData("invalid_arguments", "slack_rejected", "invalid_arguments")]
    public async Task An_ok_false_answer_with_a_200_status_fails_permanently(string error, string code, string advice)
    {
        var slack = new FakeSlack(_ => FakeSlack.Error(error, HttpStatusCode.OK));

        var failure = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(slack, cursor: null));

        Assert.Equal(code, failure.Code);
        Assert.Contains(error, failure.Message);
        Assert.Contains(advice, failure.Message);
    }

    [Fact]
    public async Task A_missing_scope_names_the_scope_Slack_says_it_needed()
    {
        var slack = new FakeSlack(_ => FakeSlack.Json("""{ "ok": false, "error": "missing_scope", "needed": "channels:history", "provided": "chat:write" }"""));

        var failure = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(slack, cursor: null));

        Assert.Contains("channels:history", failure.Message);
    }

    [Fact]
    public async Task An_ok_true_answer_with_a_200_status_is_the_only_one_that_succeeds()
    {
        var channel = new FakeChannel();
        channel.Add("1700000000.000100");

        var result = await Poll(channel.Slack, cursor: null);

        Assert.Single(result.Events);
    }

    [Theory]
    [InlineData("ratelimited", HttpStatusCode.OK)]
    [InlineData("ratelimited", HttpStatusCode.TooManyRequests)]
    [InlineData("internal_error", HttpStatusCode.OK)]
    [InlineData("service_unavailable", HttpStatusCode.OK)]
    public async Task Slack_trouble_is_transient_whatever_the_status(string error, HttpStatusCode status)
    {
        var slack = new FakeSlack(_ => FakeSlack.Error(error, status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Retry_after_is_honoured(HttpStatusCode status)
    {
        var slack = new FakeSlack(_ =>
        {
            var response = FakeSlack.Error("ratelimited", status);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));

        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
    }

    [Fact]
    public async Task A_429_without_retry_after_is_still_transient()
    {
        var slack = new FakeSlack(_ => FakeSlack.Error("ratelimited", HttpStatusCode.TooManyRequests));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));

        Assert.Null(error.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Server_errors_are_transient_even_with_an_html_body(HttpStatusCode status)
    {
        var slack = new FakeSlack(_ => FakeSlack.Json("<html>gateway</html>", status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));
    }

    [Fact]
    public async Task An_unreachable_server_is_transient()
    {
        var slack = new FakeSlack(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_transient_and_quoted_truncated()
    {
        var slack = new FakeSlack(_ => FakeSlack.Json("<html>proxy error " + new string('x', 1000) + "</html>"));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));

        Assert.Contains("<html>proxy error", error.Message);
        Assert.Contains("...", error.Message);
        Assert.True(error.Message.Length < 500);
    }

    [Theory]
    [InlineData("""{ "messages": [] }""")]
    [InlineData("""{ "ok": "yes", "messages": [] }""")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task A_body_without_a_boolean_ok_is_transient(string body)
    {
        var slack = new FakeSlack(_ => FakeSlack.Json(body));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));
    }

    [Fact]
    public async Task An_ok_answer_without_messages_is_transient_and_quoted()
    {
        var slack = new FakeSlack(_ => FakeSlack.Json("""{ "ok": true, "has_more": false }"""));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));

        Assert.Contains("has_more", error.Message);
    }

    [Theory]
    [InlineData("""{ "ok": true, "messages": [ { "text": "no ts" } ] }""")]
    [InlineData("""{ "ok": true, "messages": [ { "ts": "yesterday" } ] }""")]
    public async Task A_message_without_a_readable_ts_is_transient(string body)
    {
        var slack = new FakeSlack(_ => FakeSlack.Json(body));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(slack, cursor: null));
    }

    [Theory]
    [InlineData("""{ "something": "else" }""")]
    [InlineData("""{ "newest_seen_ts": "later", "seen_ts": [] }""")]
    [InlineData("""{ "newest_seen_ts": "1700000000.000100" }""")]
    public async Task A_cursor_this_version_cannot_read_starts_over(string cursor)
    {
        var channel = new FakeChannel();
        channel.Add("1700000000.000100");

        var result = await Poll(channel.Slack, JsonDocument.Parse(cursor).RootElement);

        Assert.Equal(["1700000000.000100"], Keys(result));
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var trigger = new NewMessageTrigger(new FakeChannel().Slack);

        Assert.Equal("slack.new_message", trigger.Type);
        Assert.Equal("slack", trigger.ServiceId);
        Assert.Equal(NodeKind.Trigger, trigger.Kind);
    }
}
