using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.GitHub;
using Area.Core.Catalog;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub.Tests;

public class CommentIssueReactionTests
{
    private const string Parameters = """{ "owner": "octo", "repo": "demo", "issue_number": 7, "body": "Thanks, fixed." }""";

    private const string Created = """{ "id": 1, "html_url": "https://github.com/o/r/issues/7#issuecomment-1" }""";

    internal static CommentIssueReaction Create(FakeHandler handler, string? token = "ghp_token")
    {
        var settings = new Dictionary<string, string?> { ["GITHUB_TOKEN"] = token };
        var services = new ServiceCollection();
        services.AddGitHubConnector(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddHttpClient(GitHubConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<INodeType>().OfType<CommentIssueReaction>().Single();
    }

    internal static Task<JsonObject> Run(
        CommentIssueReaction node, string parameters = Parameters, IConnectionAccessor? connection = null) =>
        node.ExecuteAsync(
            new ReactionContext(Guid.NewGuid(), "step-1", JsonDocument.Parse(parameters).RootElement, connection!),
            CancellationToken.None);

    private static IReadOnlyList<ValidationError> Validate(string parameters) =>
        Create(new FakeHandler(HttpStatusCode.Created)).Validate(JsonDocument.Parse(parameters).RootElement);

    [Fact]
    public async Task Posts_the_body_to_the_comments_of_the_issue_and_returns_the_comment_address()
    {
        var handler = new FakeHandler(HttpStatusCode.Created, Created);

        var output = await Run(Create(handler));

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://api.github.com/repos/octo/demo/issues/7/comments", sent.Uri.ToString());
        Assert.Equal("Bearer ghp_token", sent.Authorization);
        Assert.Equal("application/vnd.github+json", sent.Accept);
        Assert.Equal("area-server", sent.UserAgent);
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal("""{"body":"Thanks, fixed."}""", sent.Body);
        Assert.Equal("https://github.com/o/r/issues/7#issuecomment-1", (string?)output["url"]);
    }

    [Fact]
    public async Task Without_a_token_the_call_is_sent_anonymously()
    {
        var handler = new FakeHandler(HttpStatusCode.Created, Created);

        await Run(Create(handler, token: null));

        Assert.Null(Assert.Single(handler.Sent).Authorization);
    }

    [Fact]
    public async Task A_rejected_token_is_permanent()
    {
        var node = Create(new FakeHandler(HttpStatusCode.Unauthorized));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(node));
        Assert.Equal("github_unauthorized", error.Code);
        Assert.Contains("GITHUB_TOKEN", error.Message);
        Assert.DoesNotContain("ghp_token", error.Message);
    }

    [Fact]
    public async Task A_403_with_an_exhausted_quota_is_transient()
    {
        var node = Create(new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.Add("X-RateLimit-Remaining", "0");
            return response;
        }));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Fact]
    public async Task A_403_whose_message_names_the_rate_limit_is_transient()
    {
        var node = Create(new FakeHandler(HttpStatusCode.Forbidden, """{ "message": "API rate limit exceeded for user." }"""));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Fact]
    public async Task The_retry_after_of_a_secondary_limit_is_given_to_the_engine()
    {
        var node = Create(new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        }));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
    }

    [Fact]
    public async Task Any_other_403_is_a_permanent_permission_error()
    {
        var node = Create(new FakeHandler(HttpStatusCode.Forbidden, """{ "message": "Resource not accessible by personal access token" }"""));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(node));
        Assert.Equal("github_forbidden", error.Code);
    }

    [Fact]
    public async Task A_missing_issue_or_repository_is_permanent()
    {
        var node = Create(new FakeHandler(HttpStatusCode.NotFound));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(node));
        Assert.Equal("issue_not_found", error.Code);
    }

    [Fact]
    public async Task A_rejected_body_is_permanent()
    {
        var node = Create(new FakeHandler(HttpStatusCode.UnprocessableEntity));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Run(node));
        Assert.Equal("comment_rejected", error.Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_server_error_or_a_429_is_transient(HttpStatusCode status)
    {
        var node = Create(new FakeHandler(status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Fact]
    public async Task A_network_failure_is_transient()
    {
        var node = Create(new FakeHandler(_ => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Theory]
    [InlineData("""{ "id": 1 }""")]
    [InlineData("""{ "html_url": "" }""")]
    [InlineData("<html>maintenance</html>")]
    public async Task A_success_without_a_comment_address_is_transient(string body)
    {
        var node = Create(new FakeHandler(HttpStatusCode.Created, body));

        await Assert.ThrowsAsync<TransientNodeException>(() => Run(node));
    }

    [Fact]
    public async Task The_step_key_appears_in_a_transient_error_but_is_never_sent()
    {
        var handler = new FakeHandler(HttpStatusCode.BadGateway);

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Run(Create(handler)));

        Assert.Contains("step-1", error.Message);
        Assert.DoesNotContain("step-1", Assert.Single(handler.Sent).Body);
    }

    [Theory]
    [InlineData("""{ "owner": "octo", "repo": "demo", "issue_number": 7, "body": "" }""", "body")]
    [InlineData("""{ "owner": "octo", "repo": "demo", "issue_number": 7 }""", "body")]
    [InlineData("""{ "owner": "oc to", "repo": "demo", "issue_number": 7, "body": "hi" }""", "owner")]
    [InlineData("""{ "owner": "octo", "repo": "a/b", "issue_number": 7, "body": "hi" }""", "repo")]
    [InlineData("""{ "owner": "octo", "repo": "..", "issue_number": 7, "body": "hi" }""", "repo")]
    [InlineData("""{ "owner": "octo", "repo": "demo", "issue_number": 0, "body": "hi" }""", "issue_number")]
    [InlineData("""{ "owner": "octo", "repo": "demo", "issue_number": -3, "body": "hi" }""", "issue_number")]
    public void A_missing_blank_or_malformed_parameter_is_rejected(string parameters, string path)
    {
        Assert.Contains(Validate(parameters), e => e.Path == path);
    }

    [Fact]
    public void The_body_is_limited_to_65536_characters()
    {
        string With(int length) =>
            $$"""{ "owner": "octo", "repo": "demo", "issue_number": 7, "body": "{{new string('a', length)}}" }""";

        Assert.Empty(Validate(With(65536)));
        Assert.Contains(Validate(With(65537)), e => e.Path == "body");
    }

    [Fact]
    public void Valid_parameters_are_accepted()
    {
        Assert.Empty(Validate(Parameters));
    }

    [Fact]
    public void The_published_schema_marks_all_four_parameters_required()
    {
        var schema = Schemas.Parameters(typeof(CommentIssueParams));

        // The web and mobile clients build their form out of about.json: a parameter missing from
        // this list is offered as optional, although the engine refuses an area that leaves it out.
        var required = schema["required"]!.AsArray().Select(n => (string?)n).OrderBy(n => n).ToList();
        Assert.Equal(["body", "issue_number", "owner", "repo"], required);
    }
}
