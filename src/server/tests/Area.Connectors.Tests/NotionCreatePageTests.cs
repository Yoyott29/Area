using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Notion;

namespace Area.Connectors.Tests;

public class NotionCreatePageTests
{
    private const string DatabaseId = "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b";

    private const string PageId = "a1b2c3d4e5f60718293a4b5c6d7e8f90";

    private static FakeNotion Accepting() => new(_ => FakeNotion.Json(
        """{ "object": "page", "id": "new-page-1", "url": "https://www.notion.so/new-page-1", "archived": false, "properties": {} }"""));

    private static Task<System.Text.Json.Nodes.JsonObject> Create(
        IHttpClientFactory notion, string parameters, IConnectionAccessor? connection = null) =>
        new CreatePageReaction(notion).ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "run-1/step-1", JsonDocument.Parse(parameters).RootElement, connection ?? new Connected("stored-token")),
            CancellationToken.None);

    [Fact]
    public async Task A_page_is_created_in_a_database_with_a_title_and_one_paragraph_per_line()
    {
        var notion = Accepting();

        var output = await Create(notion, $$"""
            { "database_id": "{{DatabaseId}}", "title": "Release notes", "body": "First line\r\n\r\nSecond \"quoted\" ü line\nThird" }
            """);

        Assert.Equal("new-page-1", (string?)output["page_id"]);
        Assert.Equal("https://www.notion.so/new-page-1", (string?)output["page_url"]);

        var request = Assert.Single(notion.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.notion.com/v1/pages", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer stored-token", request.Authorization);
        Assert.Equal("2022-06-28", request.Version);
        Assert.Equal("application/json", request.Accept);

        var body = request.Json;
        Assert.Equal(DatabaseId, body.GetProperty("parent").GetProperty("database_id").GetString());
        Assert.False(body.GetProperty("parent").TryGetProperty("page_id", out _));
        var title = body.GetProperty("properties").GetProperty("title").GetProperty("title");
        var run = Assert.Single(title.EnumerateArray());
        Assert.Equal("text", run.GetProperty("type").GetString());
        Assert.Equal("Release notes", run.GetProperty("text").GetProperty("content").GetString());

        // The blank line makes no block, and the CRLF leaves no carriage return behind.
        var lines = body.GetProperty("children").EnumerateArray().ToList();
        Assert.All(lines, block => Assert.Equal("paragraph", block.GetProperty("type").GetString()));
        Assert.Equal(
            ["First line", "Second \"quoted\" ü line", "Third"],
            lines.Select(block => block.GetProperty("paragraph").GetProperty("rich_text")[0].GetProperty("text").GetProperty("content").GetString()));
    }

    [Fact]
    public async Task A_page_parent_uses_page_id_and_no_body_means_no_children()
    {
        var notion = Accepting();

        await Create(notion, $$"""{ "page_id": "{{PageId}}", "title": "Child" }""");

        var body = Assert.Single(notion.Requests).Json;
        Assert.Equal(PageId, body.GetProperty("parent").GetProperty("page_id").GetString());
        Assert.False(body.GetProperty("parent").TryGetProperty("database_id", out _));
        Assert.False(body.TryGetProperty("children", out _));
    }

    [Fact]
    public async Task An_empty_database_id_next_to_a_page_id_counts_as_not_set()
    {
        var notion = Accepting();

        await Create(notion, $$"""{ "database_id": "", "page_id": "{{PageId}}", "title": "Child" }""");

        Assert.Equal(PageId, Assert.Single(notion.Requests).Json.GetProperty("parent").GetProperty("page_id").GetString());
    }

    [Theory]
    [InlineData("""{ "title": "Orphan" }""")]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "page_id": "a1b2c3d4e5f60718293a4b5c6d7e8f90", "title": "Twice" }""")]
    public async Task Exactly_one_parent_is_required_before_any_call(string parameters)
    {
        var notion = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Create(notion, parameters));

        Assert.Equal("invalid_params", error.Code);
        Assert.Contains("database_id", error.Message);
        Assert.Contains("page_id", error.Message);
        Assert.Empty(notion.Requests);
    }

    [Theory]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b" }""")]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "title": "" }""")]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "title": "Ok", "body": "" }""")]
    [InlineData("""{ "database_id": "not-an-id", "title": "Ok" }""")]
    [InlineData("""{ "page_id": "0F1E2D3C-4B5A-6978-8A9B-0C1D2E3F4A5B", "title": "Ok" }""")]
    public async Task Bad_parameters_fail_with_invalid_params_before_any_call(string parameters)
    {
        var notion = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Create(notion, parameters));

        Assert.Equal("invalid_params", error.Code);
        Assert.Empty(notion.Requests);
    }

    [Fact]
    public async Task A_title_of_501_characters_is_refused_and_500_is_accepted()
    {
        var notion = Accepting();

        await Assert.ThrowsAsync<PermanentNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "{{new string('x', 501)}}" }"""));
        await Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "{{new string('x', 500)}}" }""");

        Assert.Single(notion.Requests);
    }

    [Theory]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b" }""", "title", ValidationCodes.MissingField)]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "title": "" }""", "title", ValidationCodes.EmptyValue)]
    [InlineData("""{ "database_id": "nope", "title": "Ok" }""", "database_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "page_id": "nope", "title": "Ok" }""", "page_id", ValidationCodes.BadFormat)]
    [InlineData("""{ "database_id": "0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b", "title": "Ok", "body": "" }""", "body", ValidationCodes.OutOfRange)]
    public void Parameters_are_checked_at_save_time_too(string parameters, string path, string code)
    {
        var error = Assert.Single(new CreatePageReaction(Accepting()).Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Without_a_connection_the_reaction_fails_permanently_and_calls_nothing()
    {
        var notion = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }""", new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(notion.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "unauthorized", "notion_unauthorized")]
    [InlineData(HttpStatusCode.Forbidden, "restricted_resource", "notion_forbidden")]
    [InlineData(HttpStatusCode.NotFound, "object_not_found", "notion_not_found")]
    [InlineData(HttpStatusCode.BadRequest, "validation_error", "notion_rejected")]
    public async Task Answers_the_user_has_to_act_on_are_permanent(HttpStatusCode status, string notionCode, string code)
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(status, notionCode, "Details from Notion."));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));

        Assert.Equal(code, error.Code);
        Assert.Contains("Details from Notion.", error.Message);
    }

    [Fact]
    public async Task A_404_names_the_parent_that_is_unknown()
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(HttpStatusCode.NotFound, "object_not_found"));

        var inDatabase = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));
        var underPage = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Create(notion, $$"""{ "page_id": "{{PageId}}", "title": "Hi" }"""));

        Assert.Contains($"database {DatabaseId}", inDatabase.Message);
        Assert.Contains($"page {PageId}", underPage.Message);
    }

    [Fact]
    public async Task A_429_is_transient_and_keeps_retry_after()
    {
        var notion = new FakeNotion(_ =>
        {
            var response = FakeNotion.Error(HttpStatusCode.TooManyRequests, "rate_limited");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(3));
            return response;
        });

        var error = await Assert.ThrowsAsync<TransientNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));

        Assert.Equal(TimeSpan.FromSeconds(3), error.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "internal_server_error")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "service_unavailable")]
    [InlineData(HttpStatusCode.Conflict, "conflict_error")]
    public async Task Server_errors_and_conflicts_are_transient(HttpStatusCode status, string notionCode)
    {
        var notion = new FakeNotion(_ => FakeNotion.Error(status, notionCode));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));
    }

    [Fact]
    public async Task An_unreachable_server_is_transient()
    {
        var notion = new FakeNotion(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));
    }

    [Theory]
    [InlineData("<html>proxy error</html>")]
    [InlineData("""{ "object": "page" }""")]
    public async Task An_answer_that_is_not_a_page_is_transient_and_quoted(string answer)
    {
        var notion = new FakeNotion(_ => FakeNotion.Json(answer));

        var error = await Assert.ThrowsAsync<TransientNodeException>(
            () => Create(notion, $$"""{ "database_id": "{{DatabaseId}}", "title": "Hi" }"""));

        Assert.Contains(answer, error.Message);
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var reaction = new CreatePageReaction(Accepting());

        Assert.Equal("notion.create_page", reaction.Type);
        Assert.Equal("notion", reaction.ServiceId);
        Assert.Equal(NodeKind.Reaction, reaction.Kind);
    }
}
