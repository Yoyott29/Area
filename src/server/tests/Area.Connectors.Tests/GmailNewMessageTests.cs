using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Gmail;

namespace Area.Connectors.Tests;

public class GmailNewMessageTests
{
    /// <summary>A mailbox the fake Gmail serves: id -> internalDate in epoch milliseconds.</summary>
    private sealed class Mailbox
    {
        public Dictionary<string, long> Messages { get; } = [];

        public HashSet<string> DeletedAfterListing { get; } = [];

        public FakeGmail Gmail { get; }

        public Mailbox() => Gmail = new FakeGmail(Answer);

        private HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/gmail/v1/users/me/messages")
            {
                if (Messages.Count == 0)
                {
                    return FakeGmail.Json("""{ "resultSizeEstimate": 0 }""");
                }
                var refs = Messages.OrderByDescending(m => m.Value)
                    .Select(m => new { id = m.Key, threadId = "t-" + m.Key });
                return FakeGmail.Json(JsonSerializer.Serialize(new { messages = refs, nextPageToken = "next" }));
            }

            var id = Uri.UnescapeDataString(path["/gmail/v1/users/me/messages/".Length..]);
            if (DeletedAfterListing.Contains(id) || !Messages.TryGetValue(id, out var ms))
            {
                return FakeGmail.Json("""{ "error": { "code": 404, "message": "Requested entity was not found." } }""", HttpStatusCode.NotFound);
            }
            return FakeGmail.Json(JsonSerializer.Serialize(new
            {
                id,
                threadId = "t-" + id,
                labelIds = new[] { "INBOX", "UNREAD" },
                snippet = "Snippet of " + id,
                internalDate = ms.ToString(System.Globalization.CultureInfo.InvariantCulture),
                payload = new
                {
                    headers = new[]
                    {
                        new { name = "Subject", value = "Subject " + id },
                        new { name = "From", value = "Alice <alice@example.com>" },
                    },
                },
            }));
        }
    }

    private static readonly GmailOptions WithToken = new("env-token", "me");

    private static TriggerContext Context(string parameters, JsonElement? cursor, IConnectionAccessor? connection = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, connection ?? new NotConnected());

    private static Task<PollResult> Poll(IHttpClientFactory gmail, JsonElement? cursor, string parameters = "{}", GmailOptions? options = null, IConnectionAccessor? connection = null) =>
        new NewMessageTrigger(gmail, options ?? WithToken).PollAsync(Context(parameters, cursor, connection), CancellationToken.None);

    private static IEnumerable<string> Keys(PollResult result) => result.Events.Select(e => e.Key);

    [Fact]
    public async Task The_first_poll_stores_the_cursor_and_fires_nothing()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["old"] = 1_764_900_000_000;
        mailbox.Messages["newest"] = 1_764_900_005_000;
        mailbox.Messages["middle"] = 1_764_900_002_000;

        var seeded = await Poll(mailbox.Gmail, cursor: null);

        // Mail that was already in the inbox when the workflow started is not news to it.
        Assert.Empty(seeded.Events);

        var cursor = seeded.NextCursor!.Value;
        Assert.Equal(1_764_900_005_000, cursor.GetProperty("newest_seen_ms").GetInt64());
        Assert.Equal(["newest"], cursor.GetProperty("seen_ids").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task A_message_that_arrives_afterwards_publishes_its_whole_output()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["old"] = 1_764_900_000_000;
        var seeded = await Poll(mailbox.Gmail, cursor: null);

        mailbox.Messages["newest"] = 1_764_900_005_000;
        var fired = Assert.Single((await Poll(mailbox.Gmail, seeded.NextCursor)).Events);

        Assert.Equal("newest", fired.Key);
        var output = (NewMessageOutput)fired.Output;
        Assert.Equal("t-newest", output.ThreadId);
        Assert.Equal("Alice <alice@example.com>", output.From);
        Assert.Equal("", output.To);
        Assert.Equal("Subject newest", output.Subject);
        Assert.Equal("Snippet of newest", output.Snippet);
        Assert.Equal("2025-12-05T02:00:05.000Z", output.ReceivedAt);
        Assert.Equal(["INBOX", "UNREAD"], output.LabelIds);
    }

    [Fact]
    public async Task An_empty_mailbox_stores_a_zero_cursor_and_the_first_message_then_fires()
    {
        var mailbox = new Mailbox();

        var first = await Poll(mailbox.Gmail, cursor: null);
        Assert.Empty(first.Events);
        Assert.Equal(0, first.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
        Assert.Empty(first.NextCursor!.Value.GetProperty("seen_ids").EnumerateArray());

        mailbox.Messages["hello"] = 1_764_900_000_000;
        var second = await Poll(mailbox.Gmail, first.NextCursor);
        Assert.Equal(["hello"], Keys(second));
    }

    [Fact]
    public async Task The_next_poll_fires_only_newer_messages_and_a_repeat_poll_fires_nothing()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["a"] = 1_000;
        var first = await Poll(mailbox.Gmail, cursor: null);

        mailbox.Messages["c"] = 3_000;
        mailbox.Messages["b"] = 2_000;
        var second = await Poll(mailbox.Gmail, first.NextCursor);
        Assert.Equal(["b", "c"], Keys(second));

        var repeat = await Poll(mailbox.Gmail, second.NextCursor);
        Assert.Empty(repeat.Events);
        Assert.Equal(3_000, repeat.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
    }

    [Fact]
    public async Task Messages_sharing_the_newest_millisecond_each_fire_once()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["seed"] = 4_000;
        var seeded = await Poll(mailbox.Gmail, cursor: null);

        // Same millisecond as each other: the id, not the time, tells them apart.
        mailbox.Messages["x"] = 5_000;
        var first = await Poll(mailbox.Gmail, seeded.NextCursor);
        Assert.Equal(["x"], Keys(first));

        mailbox.Messages["y"] = 5_000;
        var second = await Poll(mailbox.Gmail, first.NextCursor);
        Assert.Equal(["y"], Keys(second));
        Assert.Equal(["x", "y"], second.NextCursor!.Value.GetProperty("seen_ids").EnumerateArray().Select(e => e.GetString()));

        var third = await Poll(mailbox.Gmail, second.NextCursor);
        Assert.Empty(third.Events);
    }

    [Fact]
    public async Task Ids_already_in_the_cursor_are_not_read_again()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["x"] = 5_000;
        var first = await Poll(mailbox.Gmail, cursor: null);
        mailbox.Gmail.Requests.Clear();

        await Poll(mailbox.Gmail, first.NextCursor);

        Assert.DoesNotContain(mailbox.Gmail.Requests, r => r.Uri.AbsolutePath.EndsWith("/messages/x", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_message_deleted_between_list_and_read_is_skipped()
    {
        var mailbox = new Mailbox();
        mailbox.Messages["a"] = 1_000;
        var first = await Poll(mailbox.Gmail, cursor: null);

        mailbox.Messages["gone"] = 2_000;
        mailbox.Messages["kept"] = 3_000;
        mailbox.DeletedAfterListing.Add("gone");
        var second = await Poll(mailbox.Gmail, first.NextCursor);

        Assert.Equal(["kept"], Keys(second));
    }

    [Fact]
    public async Task The_query_is_url_encoded_and_max_results_reaches_the_request()
    {
        var mailbox = new Mailbox();

        await Poll(mailbox.Gmail, cursor: null, """{ "query": "from:alice@example.com is:unread", "max_results": 25 }""");

        var list = Assert.Single(mailbox.Gmail.Requests);
        Assert.Equal(HttpMethod.Get, list.Method);
        Assert.Contains("q=from%3Aalice%40example.com%20is%3Aunread", list.Uri.AbsoluteUri);
        Assert.Contains("maxResults=25", list.Uri.Query);
        Assert.Equal("Bearer env-token", list.Authorization);
    }

    [Fact]
    public async Task Optional_parameters_may_be_left_out()
    {
        var mailbox = new Mailbox();
        var trigger = new NewMessageTrigger(mailbox.Gmail, WithToken);

        Assert.Empty(trigger.Validate(JsonDocument.Parse("{}").RootElement));
        await Poll(mailbox.Gmail, cursor: null);

        var list = Assert.Single(mailbox.Gmail.Requests);
        Assert.Contains("maxResults=10", list.Uri.Query);
        Assert.DoesNotContain("q=", list.Uri.Query);
    }

    [Theory]
    [InlineData("""{ "max_results": 0 }""", "max_results")]
    [InlineData("""{ "max_results": 51 }""", "max_results")]
    public void Out_of_range_max_results_is_rejected(string parameters, string path)
    {
        var trigger = new NewMessageTrigger(new Mailbox().Gmail, WithToken);

        var error = Assert.Single(trigger.Validate(JsonDocument.Parse(parameters).RootElement));
        Assert.Equal(path, error.Path);
    }

    [Fact]
    public async Task A_stored_connection_wins_over_the_environment_token()
    {
        var mailbox = new Mailbox();

        await Poll(mailbox.Gmail, cursor: null, connection: new Connected("stored-token"));

        Assert.Equal("Bearer stored-token", Assert.Single(mailbox.Gmail.Requests).Authorization);
    }

    [Fact]
    public async Task Without_any_token_the_poll_fails_permanently_and_calls_nothing()
    {
        var mailbox = new Mailbox();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(mailbox.Gmail, cursor: null, options: new GmailOptions(null, "me")));

        Assert.Equal("no_credentials", error.Code);
        Assert.Contains("GMAIL_ACCESS_TOKEN", error.Message);
        Assert.Empty(mailbox.Gmail.Requests);
    }

    [Fact]
    public async Task A_401_is_permanent_with_the_unauthorized_code()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json(
            """{ "error": { "code": 401, "message": "Request had invalid authentication credentials.", "status": "UNAUTHENTICATED" } }""",
            HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(gmail, cursor: null));

        Assert.Equal("gmail_unauthorized", error.Code);
    }

    [Fact]
    public async Task A_403_for_missing_scopes_is_permanent_and_names_the_scope_problem()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json(
            """{ "error": { "code": 403, "message": "Request had insufficient authentication scopes." } }""",
            HttpStatusCode.Forbidden));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(gmail, cursor: null));

        Assert.Equal("gmail_forbidden", error.Code);
    }

    [Fact]
    public async Task A_403_permission_denied_is_permanent_rather_than_a_forever_retry()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json(
            """{ "error": { "code": 403, "message": "The caller does not have permission" } }""",
            HttpStatusCode.Forbidden));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(gmail, cursor: null));

        Assert.Equal("gmail_forbidden", error.Code);
    }

    [Fact]
    public async Task A_429_is_transient_and_keeps_retry_after()
    {
        var gmail = new FakeGmail(_ =>
        {
            var response = FakeGmail.Json("""{ "error": { "code": 429 } }""", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gmail, cursor: null));

        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
    }

    [Fact]
    public async Task A_403_user_rate_limit_is_transient()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json(
            """{ "error": { "code": 403, "errors": [ { "reason": "userRateLimitExceeded" } ] } }""",
            HttpStatusCode.Forbidden));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gmail, cursor: null));
    }

    [Fact]
    public async Task A_404_on_the_list_means_the_account_is_unavailable()
    {
        var gmail = new FakeGmail(_ => FakeGmail.Json("""{ "error": { "code": 404 } }""", HttpStatusCode.NotFound));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(gmail, cursor: null));

        Assert.Equal("gmail_account_unavailable", error.Code);
    }

    [Fact]
    public async Task A_server_error_or_a_body_that_is_not_json_is_transient()
    {
        var down = new FakeGmail(_ => FakeGmail.Json("{}", HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(down, cursor: null));

        var garbled = new FakeGmail(_ => FakeGmail.Json("<html>proxy error</html>"));
        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(garbled, cursor: null));
    }

    [Fact]
    public async Task An_unreachable_server_is_transient()
    {
        var gmail = new FakeGmail(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gmail, cursor: null));
    }
}
