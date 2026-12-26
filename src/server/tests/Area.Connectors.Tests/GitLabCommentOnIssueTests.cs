using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.GitLab;

namespace Area.Connectors.Tests;

public class GitLabCommentOnIssueTests
{
    private static FakeGitLab Accepting(long noteId = 9001) => new(_ => FakeGitLab.Created(noteId));

    private static Task<JsonObject> Comment(
        IHttpClientFactory gitlab, string? parameters = null, IConnectionAccessor? connection = null, GitLabOptions? options = null) =>
        GitLabCalls.Comment(gitlab, parameters, connection, options);

    [Fact]
    public async Task A_note_is_posted_with_one_signed_call_and_its_id_is_the_output()
    {
        var gitlab = Accepting(noteId: 4242);

        var output = await Comment(gitlab);

        Assert.Equal(4242, (long?)output["note_id"]);
        var request = Assert.Single(gitlab.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://gitlab.com/api/v4/projects/group%2Fproject/issues/7/notes", request.Uri.OriginalString);
        Assert.Equal($"Bearer {GitLabCalls.Token}", request.Authorization);
    }

    [Fact]
    public async Task The_note_text_travels_in_a_JSON_request_body()
    {
        var gitlab = Accepting();
        const string text = "Build \"42\" passed ü\nnext line & 100% ?x=1#frag /../ {{not a reference}}";
        var parameters = JsonSerializer.Serialize(new { project = "group/project", issue_iid = 7, body = text });

        await Comment(gitlab, parameters);

        var request = Assert.Single(gitlab.Requests);
        Assert.Equal("application/json", request.ContentType);
        Assert.Equal(text, request.Json.GetProperty("body").GetString());
        Assert.Equal(["body"], request.Json.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task No_part_of_the_note_text_reaches_the_URL()
    {
        var gitlab = Accepting();
        const string text = "distinct-note-text with spaces & symbols?";
        var parameters = JsonSerializer.Serialize(new { project = "group/project", issue_iid = 7, body = text });

        await Comment(gitlab, parameters);

        var request = Assert.Single(gitlab.Requests);
        Assert.Empty(request.Uri.Query);
        Assert.Empty(request.Uri.Fragment);
        Assert.DoesNotContain("distinct", request.Uri.OriginalString);
        Assert.DoesNotContain("symbols", request.Uri.OriginalString);
    }

    [Fact]
    public async Task A_project_given_as_group_slash_project_appears_URL_encoded_exactly_once_in_the_request_path()
    {
        var gitlab = Accepting();

        await Comment(gitlab, """{ "project": "my-group/my.project", "issue_iid": 7, "body": "hi" }""");

        var request = Assert.Single(gitlab.Requests);
        Assert.Equal("/api/v4/projects/my-group%2Fmy.project/issues/7/notes", request.Path);
        Assert.DoesNotContain("%25", request.Uri.OriginalString);
    }

    [Fact]
    public async Task A_project_in_nested_subgroups_has_every_slash_encoded()
    {
        var gitlab = Accepting();

        await Comment(gitlab, """{ "project": "group/subgroup/project", "issue_iid": 7, "body": "hi" }""");

        Assert.Equal("/api/v4/projects/group%2Fsubgroup%2Fproject/issues/7/notes", Assert.Single(gitlab.Requests).Path);
    }

    [Fact]
    public async Task A_numeric_project_id_appears_as_is_in_the_request_path()
    {
        var gitlab = Accepting();

        await Comment(gitlab, """{ "project": "12345", "issue_iid": 7, "body": "hi" }""");

        Assert.Equal("/api/v4/projects/12345/issues/7/notes", Assert.Single(gitlab.Requests).Path);
    }

    [Fact]
    public async Task A_self_managed_instance_is_called_at_its_own_root()
    {
        var gitlab = Accepting();

        await Comment(gitlab, options: new GitLabOptions("https://git.example.com"));

        Assert.Equal(
            "https://git.example.com/api/v4/projects/group%2Fproject/issues/7/notes",
            Assert.Single(gitlab.Requests).Uri.OriginalString);
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var reaction = new CommentOnIssueReaction(Accepting(), new GitLabOptions(null));

        Assert.Equal("gitlab.comment_on_issue", reaction.Type);
        Assert.Equal("gitlab", reaction.ServiceId);
        Assert.Equal(NodeKind.Reaction, reaction.Kind);
    }

    [Theory]
    [InlineData("""{ "project": "12345", "issue_iid": 1, "body": "hi" }""")]
    [InlineData("""{ "project": "group/project", "issue_iid": 2147483647, "body": "hi" }""")]
    [InlineData("""{ "project": "group/sub-group/my_project.v2", "issue_iid": 7, "body": "# Title\n\n- item" }""")]
    public void Good_parameters_are_accepted(string parameters)
    {
        Assert.Empty(new CommentOnIssueReaction(Accepting(), new GitLabOptions(null)).Validate(JsonDocument.Parse(parameters).RootElement));
    }

    [Fact]
    public void A_note_of_a_million_characters_is_accepted_and_one_more_is_not()
    {
        var reaction = new CommentOnIssueReaction(Accepting(), new GitLabOptions(null));

        Assert.Empty(reaction.Validate(JsonDocument.Parse(
            $$"""{ "project": "group/project", "issue_iid": 7, "body": "{{new string('a', 1_000_000)}}" }""").RootElement));

        var error = Assert.Single(reaction.Validate(JsonDocument.Parse(
            $$"""{ "project": "group/project", "issue_iid": 7, "body": "{{new string('a', 1_000_001)}}" }""").RootElement));
        Assert.Equal("body", error.Path);
        Assert.Equal(ValidationCodes.OutOfRange, error.Code);
    }

    [Theory]
    [InlineData("""{ "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.MissingField)]
    [InlineData("""{ "project": "", "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.EmptyValue)]
    [InlineData("""{ "project": "project", "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/", "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group%2Fproject", "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/..", "issue_iid": 7, "body": "hi" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/project", "body": "hi" }""", "issue_iid", ValidationCodes.MissingField)]
    [InlineData("""{ "project": "group/project", "issue_iid": 0, "body": "hi" }""", "issue_iid", ValidationCodes.OutOfRange)]
    [InlineData("""{ "project": "group/project", "issue_iid": -3, "body": "hi" }""", "issue_iid", ValidationCodes.OutOfRange)]
    [InlineData("""{ "project": "group/project", "issue_iid": 7 }""", "body", ValidationCodes.MissingField)]
    [InlineData("""{ "project": "group/project", "issue_iid": 7, "body": "" }""", "body", ValidationCodes.EmptyValue)]
    [InlineData("""{ "project": "group/project", "issue_iid": 7, "body": "   " }""", "body", ValidationCodes.EmptyValue)]
    public void Bad_parameters_are_rejected_at_save_time(string parameters, string path, string code)
    {
        var error = Assert.Single(new CommentOnIssueReaction(Accepting(), new GitLabOptions(null)).Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Parameters_that_turn_out_wrong_at_run_time_fail_permanently_and_call_nothing()
    {
        var gitlab = Accepting();

        // A {{ reference }} resolved to an empty text, say.
        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Comment(gitlab, """{ "project": "group/project", "issue_iid": 7, "body": "" }"""));

        Assert.Equal(ValidationCodes.InvalidParams, error.Code);
        Assert.Empty(gitlab.Requests);
    }

    [Fact]
    public async Task Without_a_connection_the_reaction_fails_with_not_connected_and_calls_nothing()
    {
        var gitlab = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Comment(gitlab, connection: new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(gitlab.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_token_fails_with_not_connected_and_calls_nothing(string token)
    {
        var gitlab = Accepting();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Comment(gitlab, connection: new Connected(token)));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(gitlab.Requests);
    }

    [Fact]
    public async Task A_provider_that_is_down_stays_transient()
    {
        var gitlab = Accepting();

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Comment(gitlab, connection: new ProviderDown()));

        Assert.Empty(gitlab.Requests);
    }
}
