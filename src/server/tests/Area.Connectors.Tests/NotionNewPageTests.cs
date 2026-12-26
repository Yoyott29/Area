using System.Globalization;
using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Notion;

namespace Area.Connectors.Tests;

public class NotionNewPageTests
{
    private const string DatabaseId = "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b";

    private sealed record Page(string Id, long Ms, bool Archived = false, string TitleProperty = "Name", string Title = "");

    /// <summary>A database the fake Notion serves: it sorts by last_edited_time and honours page_size.</summary>
    private sealed class Database
    {
        public List<Page> Pages { get; } = [];

        public FakeNotion Notion { get; }

        public Database() => Notion = new FakeNotion(Answer);

        public void Edit(string id, long ms) => Pages[Pages.FindIndex(p => p.Id == id)] = Pages.Single(p => p.Id == id) with { Ms = ms };

        private HttpResponseMessage Answer(HttpRequestMessage request)
        {
            var pageSize = Notion!.Requests[^1].Json.GetProperty("page_size").GetInt32();
            var results = Pages.OrderByDescending(p => p.Ms).Take(pageSize).Select(Render);
            return FakeNotion.Json(JsonSerializer.Serialize(new { @object = "list", results, next_cursor = (string?)null, has_more = false }));
        }

        private static object Render(Page page) => new
        {
            @object = "page",
            id = page.Id,
            url = "https://www.notion.so/" + page.Id,
            created_time = Iso(page.Ms),
            last_edited_time = Iso(page.Ms),
            archived = page.Archived,
            parent = new { type = "database_id", database_id = DatabaseId },
            properties = new Dictionary<string, object>
            {
                ["Status"] = new { id = "abc", type = "select", select = (object?)null },
                [page.TitleProperty] = new
                {
                    id = "title",
                    type = "title",
                    title = page.Title == "" ? Array.Empty<object>() : new object[] { new { type = "text", plain_text = page.Title } },
                },
            },
        };
    }

    private static string Iso(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static TriggerContext Context(string parameters, JsonElement? cursor, IConnectionAccessor? connection = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, connection ?? new Connected("stored-token"));

    private static Task<PollResult> Poll(IHttpClientFactory notion, JsonElement? cursor, string? parameters = null, IConnectionAccessor? connection = null) =>
        new NewPageTrigger(notion).PollAsync(Context(parameters ?? $$"""{ "database_id": "{{DatabaseId}}" }""", cursor, connection), CancellationToken.None);

    private static IEnumerable<string> Keys(PollResult result) => result.Events.Select(e => e.Key);

    private static IEnumerable<string?> SeenIds(PollResult result) =>
        result.NextCursor!.Value.GetProperty("seen_ids").EnumerateArray().Select(e => e.GetString());

    [Fact]
    public async Task The_first_poll_fires_only_the_newest_page_and_remembers_everything_at_that_instant()
    {
        var database = new Database();
        database.Pages.AddRange([new Page("old", 1_764_900_000_000), new Page("twin-a", 1_764_900_005_000), new Page("twin-b", 1_764_900_005_000)]);

        var first = await Poll(database.Notion, cursor: null);

        // Both twins are at the newest instant: one fires, and neither fires again at the next poll.
        Assert.Single(first.Events);
        Assert.Equal(1_764_900_005_000, first.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
        Assert.Equal(["twin-a", "twin-b"], SeenIds(first).Order());

        Assert.Empty((await Poll(database.Notion, first.NextCursor)).Events);
    }

    [Fact]
    public async Task An_empty_database_stores_a_zero_cursor_and_its_first_page_then_fires()
    {
        var database = new Database();

        var first = await Poll(database.Notion, cursor: null);
        Assert.Empty(first.Events);
        Assert.Equal(0, first.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
        Assert.Empty(SeenIds(first));

        database.Pages.Add(new Page("hello", 1_764_900_000_000));
        Assert.Equal(["hello"], Keys(await Poll(database.Notion, first.NextCursor)));
    }

    [Fact]
    public async Task The_next_poll_fires_only_newer_pages_oldest_first_and_a_repeat_fires_nothing()
    {
        var database = new Database();
        database.Pages.Add(new Page("a", 1_000));
        var first = await Poll(database.Notion, cursor: null);

        database.Pages.AddRange([new Page("c", 3_000), new Page("b", 2_000)]);
        var second = await Poll(database.Notion, first.NextCursor);
        Assert.Equal(["b", "c"], Keys(second));
        Assert.Equal(3_000, second.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
        Assert.Equal(["c"], SeenIds(second));

        Assert.Empty((await Poll(database.Notion, second.NextCursor)).Events);
    }

    [Fact]
    public async Task A_page_sharing_the_newest_instant_with_a_seen_one_still_fires_once()
    {
        var database = new Database();
        database.Pages.Add(new Page("seed", 4_000));
        var seeded = await Poll(database.Notion, cursor: null);

        database.Pages.Add(new Page("x", 5_000));
        var first = await Poll(database.Notion, seeded.NextCursor);
        Assert.Equal(["x"], Keys(first));

        // Same instant as x: the id, not the time, tells them apart.
        database.Pages.Add(new Page("y", 5_000));
        var second = await Poll(database.Notion, first.NextCursor);
        Assert.Equal(["y"], Keys(second));
        Assert.Equal(["x", "y"], SeenIds(second));

        Assert.Empty((await Poll(database.Notion, second.NextCursor)).Events);
    }

    [Fact]
    public async Task An_edited_page_is_emitted_again_under_the_same_key_so_the_engine_can_drop_it()
    {
        var database = new Database();
        database.Pages.AddRange([new Page("a", 1_000), new Page("b", 2_000)]);
        var seeded = await Poll(database.Notion, cursor: null);

        database.Edit("a", 3_000);
        var edited = Assert.Single((await Poll(database.Notion, seeded.NextCursor)).Events);

        Assert.Equal("a", edited.Key);
    }

    [Fact]
    public async Task Archived_pages_fire_nothing_but_still_move_the_cursor()
    {
        var database = new Database();
        database.Pages.Add(new Page("a", 1_000));
        var seeded = await Poll(database.Notion, cursor: null);

        database.Pages.AddRange([new Page("trashed", 3_000, Archived: true), new Page("kept", 2_000)]);
        var next = await Poll(database.Notion, seeded.NextCursor);

        Assert.Equal(["kept"], Keys(next));
        Assert.Equal(3_000, next.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
        Assert.Empty((await Poll(database.Notion, next.NextCursor)).Events);
    }

    [Fact]
    public async Task On_the_first_poll_an_archived_newest_page_is_skipped_and_the_newest_live_one_fires()
    {
        var database = new Database();
        database.Pages.AddRange([new Page("trashed", 3_000, Archived: true), new Page("live", 2_000)]);

        var first = await Poll(database.Notion, cursor: null);

        Assert.Equal(["live"], Keys(first));
        Assert.Equal(3_000, first.NextCursor!.Value.GetProperty("newest_seen_ms").GetInt64());
    }

    [Fact]
    public async Task The_output_carries_the_page_and_finds_the_title_under_any_property_name()
    {
        var database = new Database();
        database.Pages.Add(new Page("p1", 1_764_900_005_000, TitleProperty: "Tâche", Title: "My page"));

        var output = (NewPageOutput)Assert.Single((await Poll(database.Notion, cursor: null)).Events).Output;

        Assert.Equal("p1", output.PageId);
        Assert.Equal("https://www.notion.so/p1", output.PageUrl);
        Assert.Equal("My page", output.Title);
        Assert.Equal(DatabaseId, output.DatabaseId);
        Assert.Equal("2025-12-05T02:00:05.000Z", output.LastEditedAt);
        Assert.False(output.Archived);
    }

    [Fact]
    public async Task A_page_with_an_empty_title_publishes_an_empty_string()
    {
        var database = new Database();
        database.Pages.Add(new Page("p1", 1_000));

        var output = (NewPageOutput)Assert.Single((await Poll(database.Notion, cursor: null)).Events).Output;

        Assert.Equal("", output.Title);
    }

    [Fact]
    public async Task A_title_in_several_text_runs_is_joined()
    {
        var notion = new FakeNotion(_ => FakeNotion.Json("""
            { "object": "list", "results": [ { "id": "p1", "url": "https://www.notion.so/p1", "last_edited_time": "2026-12-01T10:05:00.000Z", "archived": false,
              "properties": { "Name": { "type": "title", "title": [ { "plain_text": "Hello " }, { "plain_text": "world" } ] } } } ] }
            """));

        var output = (NewPageOutput)Assert.Single((await Poll(notion, cursor: null)).Events).Output;

        // No parent in the answer: the database is the one that was asked for.
        Assert.Equal("Hello world", output.Title);
        Assert.Equal(DatabaseId, output.DatabaseId);
        Assert.Equal("2026-12-01T10:05:00.000Z", output.LastEditedAt);
    }

    [Fact]
    public async Task The_query_is_one_signed_post_sorted_by_last_edit_with_max_pages_as_page_size()
    {
        var database = new Database();

        await Poll(database.Notion, cursor: null, $$"""{ "database_id": "{{DatabaseId}}", "max_pages": 25 }""");

        var request = Assert.Single(database.Notion.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.notion.com/v1/databases/{DatabaseId}/query", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer stored-token", request.Authorization);
        Assert.Equal("2022-06-28", request.Version);
        Assert.Equal("application/json", request.Accept);
        Assert.Equal(25, request.Json.GetProperty("page_size").GetInt32());
        var sort = Assert.Single(request.Json.GetProperty("sorts").EnumerateArray());
        Assert.Equal("last_edited_time", sort.GetProperty("timestamp").GetString());
        Assert.Equal("descending", sort.GetProperty("order").GetString());
    }

    [Fact]
    public async Task Max_pages_defaults_to_ten_and_the_trigger_polls_every_minute()
    {
        var database = new Database();

        await Poll(database.Notion, cursor: null);

        Assert.Equal(10, Assert.Single(database.Notion.Requests).Json.GetProperty("page_size").GetInt32());
        Assert.Equal(TimeSpan.FromMinutes(1), new NewPageTrigger(database.Notion).DefaultPollInterval);
    }

    [Theory]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b" }""")]
    [InlineData("""{ "database_id": "0f1e2d3c4b5a69788a9b0c1d2e3f4a5b", "max_pages": 50 }""")]
    public void A_database_id_with_or_without_dashes_is_accepted(string parameters)
    {
        var trigger = new NewPageTrigger(new Database().Notion);

        Assert.Empty(trigger.Validate(JsonDocument.Parse(parameters).RootElement));
    }

    [Theory]
    [InlineData("{}", "database_id", ValidationCodes.MissingField)]
    [InlineData("""{ "database_id": "not-an-id" }""", "database_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5" }""", "database_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "database_id": "0F1E2D3C-4B5A-6978-8A9B-0C1D2E3F4A5B" }""", "database_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "max_pages": 0 }""", "max_pages", ValidationCodes.OutOfRange)]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "max_pages": 51 }""", "max_pages", ValidationCodes.OutOfRange)]
    public void Bad_parameters_are_rejected_at_save_time(string parameters, string path, string code)
    {
        var trigger = new NewPageTrigger(new Database().Notion);

        var error = Assert.Single(trigger.Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Without_a_connection_the_poll_fails_permanently_and_calls_nothing()
    {
        var database = new Database();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(database.Notion, cursor: null, connection: new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(database.Notion.Requests);
    }

    [Fact]
    public async Task A_blank_token_is_the_same_permanent_failure()
    {
        var database = new Database();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(database.Notion, cursor: null, connection: new Connected("  ")));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(database.Notion.Requests);
    }

    [Fact]
    public async Task A_provider_that_is_down_stays_transient_instead_of_failing_the_run()
    {
        var database = new Database();

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Poll(database.Notion, cursor: null, connection: new ProviderDown()));

        Assert.Empty(database.Notion.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "unauthorized", "notion_unauthorized")]
    [InlineData(HttpStatusCode.Forbidden, "restricted_resource", "notion_forbidden")]
    [InlineData(HttpStatusCode.NotFound, "object_not_found", "notion_not_found")]
    [InlineData(HttpStatusCode.BadRequest, "validation_error", "notion_rejected")]
    public async Task Answers_the_user_has_to_act_on_are_permanent(HttpStatusCode status, string notionCode, string code)
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(status, notionCode, "Details from Notion."));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(notion, cursor: null));

        Assert.Equal(code, error.Code);
        Assert.Contains(notionCode, error.Message);
        Assert.Contains("Details from Notion.", error.Message);
    }

    [Fact]
    public async Task A_404_names_the_database_that_is_unknown()
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(HttpStatusCode.NotFound, "object_not_found"));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(notion, cursor: null));

        Assert.Contains($"database {DatabaseId}", error.Message);
    }

    [Fact]
    public async Task A_401_tells_the_user_to_connect_again()
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(HttpStatusCode.Unauthorized, "unauthorized"));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(notion, cursor: null));

        Assert.Contains("Connect Notion again", error.Message);
    }

    [Fact]
    public async Task A_429_is_transient_and_keeps_retry_after()
    {
        var notion = new FakeNotion(_ =>
        {
            var response = FakeNotion.Error(HttpStatusCode.TooManyRequests, "rate_limited");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));

        Assert.Equal(TimeSpan.FromSeconds(2), error.RetryAfter);
    }

    [Fact]
    public async Task A_429_without_retry_after_is_still_transient()
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(HttpStatusCode.TooManyRequests, "rate_limited"));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));

        Assert.Null(error.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "internal_server_error")]
    [InlineData(HttpStatusCode.BadGateway, "bad_gateway")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(HttpStatusCode.Conflict, "conflict_error")]
    public async Task Server_errors_and_conflicts_are_transient(HttpStatusCode status, string notionCode)
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(status, notionCode));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));
    }

    [Fact]
    public async Task An_unreachable_server_is_transient()
    {
        var notion = new FakeNotion(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_transient_and_quoted_truncated()
    {
        var notion = new FakeNotion(_ => FakeNotion.Json("<html>proxy error " + new string('x', 1000) + "</html>"));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));

        Assert.Contains("<html>proxy error", error.Message);
        Assert.Contains("...", error.Message);
        Assert.True(error.Message.Length < 500);
    }

    [Fact]
    public async Task A_list_without_results_is_transient_and_quoted()
    {
        var notion = new FakeNotion(_ => FakeNotion.Json("""{ "object": "list", "has_more": false }"""));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));

        Assert.Contains("has_more", error.Message);
    }

    [Fact]
    public async Task A_page_without_a_readable_edit_time_is_transient()
    {
        var notion = new FakeNotion(_ => FakeNotion.Json("""{ "results": [ { "id": "p1", "last_edited_time": "yesterday" } ] }"""));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(notion, cursor: null));
    }

    [Fact]
    public async Task A_cursor_this_version_cannot_read_starts_over()
    {
        var database = new Database();
        database.Pages.Add(new Page("a", 1_000));

        var result = await Poll(database.Notion, JsonDocument.Parse("""{ "something": "else" }""").RootElement);

        Assert.Equal(["a"], Keys(result));
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var trigger = new NewPageTrigger(new Database().Notion);

        Assert.Equal("notion.new_page", trigger.Type);
        Assert.Equal("notion", trigger.ServiceId);
        Assert.Equal(NodeKind.Trigger, trigger.Kind);
    }
}
