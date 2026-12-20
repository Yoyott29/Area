using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.GitLab;

namespace Area.Connectors.Tests;

public class GitLabNewIssueTests
{
    private static Task<PollResult> Poll(
        IHttpClientFactory gitlab, JsonElement? cursor, string? parameters = null, IConnectionAccessor? connection = null, GitLabOptions? options = null) =>
        GitLabCalls.Poll(gitlab, cursor, parameters, connection, options);

    private static IEnumerable<string> Keys(PollResult result) => result.Events.Select(e => e.Key);

    private static long Cursor(PollResult result) => result.NextCursor!.Value.GetInt64();

    // ----- the cursor -----------------------------------------------------------------------------------------

    [Fact]
    public async Task The_first_poll_seeds_the_cursor_and_fires_nothing()
    {
        var project = new FakeProject();
        project.Add(101);
        project.Add(102);
        project.Add(103);

        var first = await Poll(project.GitLab, cursor: null);

        Assert.Empty(first.Events);
        Assert.Equal(103, Cursor(first));
        Assert.Empty((await Poll(project.GitLab, first.NextCursor)).Events);
    }

    [Fact]
    public async Task The_first_poll_reads_one_page_only_however_many_issues_are_open()
    {
        var project = new FakeProject();
        for (var id = 1; id <= 5; id++)
        {
            project.Add(id);
        }

        await Poll(project.GitLab, cursor: null, """{ "project": "group/project", "max_issues": 2 }""");

        Assert.Single(project.GitLab.Requests);
    }

    [Fact]
    public async Task An_empty_project_seeds_a_zero_cursor_and_its_first_issue_then_fires()
    {
        var project = new FakeProject();

        var first = await Poll(project.GitLab, cursor: null);
        Assert.Empty(first.Events);
        Assert.Equal(0, Cursor(first));

        project.Add(1);
        Assert.Equal(["1"], Keys(await Poll(project.GitLab, first.NextCursor)));
    }

    [Fact]
    public async Task The_first_poll_cursor_counts_a_confidential_issue_too()
    {
        var project = new FakeProject();
        project.Add(10);
        project.Add(11, confidential: true);

        var first = await Poll(project.GitLab, cursor: null);

        Assert.Equal(11, Cursor(first));
        Assert.Empty((await Poll(project.GitLab, first.NextCursor)).Events);
    }

    [Fact]
    public async Task A_poll_with_nothing_new_fires_nothing_and_keeps_the_cursor()
    {
        var project = new FakeProject();
        project.Add(10);
        var first = await Poll(project.GitLab, cursor: null);

        var second = await Poll(project.GitLab, first.NextCursor);

        Assert.Empty(second.Events);
        Assert.Equal(10, Cursor(second));
    }

    [Theory]
    [InlineData("""{ "something": "else" }""")]
    [InlineData("\"later\"")]
    [InlineData("-1")]
    [InlineData("null")]
    [InlineData("[]")]
    public async Task A_cursor_this_version_cannot_read_starts_over_as_a_first_poll(string cursor)
    {
        var project = new FakeProject();
        project.Add(10);

        var result = await Poll(project.GitLab, JsonDocument.Parse(cursor).RootElement);

        Assert.Empty(result.Events);
        Assert.Equal(10, Cursor(result));
    }

    // ----- what fires -----------------------------------------------------------------------------------------

    [Fact]
    public async Task An_issue_opened_after_the_first_poll_fires_once()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(11);
        var second = await Poll(project.GitLab, seeded.NextCursor);

        Assert.Equal(["11"], Keys(second));
        Assert.Equal(11, Cursor(second));
        Assert.Empty((await Poll(project.GitLab, second.NextCursor)).Events);
    }

    [Fact]
    public async Task Issues_opened_after_the_first_poll_fire_oldest_first()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(12);
        project.Add(11);
        project.Add(13);
        var second = await Poll(project.GitLab, seeded.NextCursor);

        Assert.Equal(["11", "12", "13"], Keys(second));
        Assert.Equal(13, Cursor(second));
    }

    [Fact]
    public async Task A_re_delivered_issue_with_the_same_id_and_a_newer_updated_at_fires_no_second_time()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);
        project.Add(11);
        var fired = await Poll(project.GitLab, seeded.NextCursor);
        Assert.Equal(["11"], Keys(fired));

        project.Touch(11);
        var again = await Poll(project.GitLab, fired.NextCursor);

        Assert.Empty(again.Events);
        Assert.Equal(11, Cursor(again));
    }

    [Fact]
    public async Task An_issue_that_was_already_open_at_the_first_poll_does_not_fire_when_it_is_updated_later()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Touch(10);

        Assert.Empty((await Poll(project.GitLab, seeded.NextCursor)).Events);
    }

    [Fact]
    public async Task The_same_issue_listed_twice_in_one_poll_fires_once()
    {
        var duplicated = new FakeGitLab(_ => FakeGitLab.Json(
            """[ { "id": 11, "iid": 1, "confidential": false }, { "id": 11, "iid": 1, "confidential": false } ]"""));

        var result = await Poll(duplicated, JsonDocument.Parse("10").RootElement);

        Assert.Equal(["11"], Keys(result));
    }

    // ----- paging ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_burst_bigger_than_one_page_is_read_whole_through_X_Next_Page()
    {
        var project = new FakeProject();
        project.Add(1);
        project.Add(2);
        const string parameters = """{ "project": "group/project", "max_issues": 2 }""";
        var seeded = await Poll(project.GitLab, cursor: null, parameters);

        for (var id = 3; id <= 7; id++)
        {
            project.Add(id);
        }
        var burst = await Poll(project.GitLab, seeded.NextCursor, parameters);

        Assert.Equal(["3", "4", "5", "6", "7"], Keys(burst));
        Assert.Equal(7, Cursor(burst));
        Assert.Equal([null, null, "2", "3"], project.GitLab.Requests.Select(r => r.Query("page")));
    }

    [Fact]
    public async Task Paging_stops_at_the_cursor_even_when_X_Next_Page_names_another_page()
    {
        var project = new FakeProject();
        for (var id = 1; id <= 6; id++)
        {
            project.Add(id);
        }
        const string parameters = """{ "project": "group/project", "max_issues": 2 }""";
        var seeded = await Poll(project.GitLab, cursor: null, parameters);
        project.GitLab.Requests.Clear();

        project.Add(7);
        var next = await Poll(project.GitLab, seeded.NextCursor, parameters);

        Assert.Equal(["7"], Keys(next));
        Assert.Single(project.GitLab.Requests);
    }

    [Fact]
    public async Task A_page_that_names_itself_as_the_next_one_does_not_loop()
    {
        var calls = 0;
        var stuck = new FakeGitLab(_ =>
        {
            calls++;
            var response = FakeGitLab.Json("""[ { "id": 12, "iid": 1, "confidential": false } ]""");
            response.Headers.TryAddWithoutValidation("X-Next-Page", "1");
            return response;
        });

        var result = await Poll(stuck, JsonDocument.Parse("10").RootElement);

        Assert.Equal(1, calls);
        Assert.Equal(["12"], Keys(result));
    }

    // ----- confidential issues --------------------------------------------------------------------------------

    [Fact]
    public async Task A_confidential_issue_never_fires_while_still_moving_the_cursor()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(11, confidential: true);
        var second = await Poll(project.GitLab, seeded.NextCursor);

        Assert.Empty(second.Events);
        Assert.Equal(11, Cursor(second));
        Assert.Empty((await Poll(project.GitLab, second.NextCursor)).Events);
    }

    [Fact]
    public async Task A_confidential_issue_among_public_ones_does_not_stop_the_others_firing()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(11);
        project.Add(12, confidential: true);
        project.Add(13);
        var second = await Poll(project.GitLab, seeded.NextCursor);

        Assert.Equal(["11", "13"], Keys(second));
        Assert.Equal(13, Cursor(second));
    }

    [Fact]
    public async Task An_issue_whose_confidential_field_is_missing_is_treated_as_confidential()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(11, confidential: null);
        var second = await Poll(project.GitLab, seeded.NextCursor);

        Assert.Empty(second.Events);
        Assert.Equal(11, Cursor(second));
    }

    // ----- the event ------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_output_carries_the_issue_and_keys_the_event_on_its_global_id()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(4001, iid: 7, title: "Login fails on Safari", username: "alice");
        var @event = Assert.Single((await Poll(project.GitLab, seeded.NextCursor)).Events);
        var output = (NewIssueOutput)@event.Output;

        Assert.Equal("4001", @event.Key);
        Assert.Equal("group/project", output.Project);
        Assert.Equal(7, output.IssueIid);
        Assert.Equal("Login fails on Safari", output.Title);
        Assert.Equal("https://gitlab.com/group/project/-/issues/7", output.Url);
        Assert.Equal("alice", output.Author);
        Assert.Equal("2026-01-03T18:41:00.000Z", output.CreatedAt);
    }

    [Fact]
    public async Task An_issue_without_an_author_publishes_an_empty_author()
    {
        var project = new FakeProject();
        project.Add(10);
        var seeded = await Poll(project.GitLab, cursor: null);

        project.Add(11, username: null);
        var output = (NewIssueOutput)Assert.Single((await Poll(project.GitLab, seeded.NextCursor)).Events).Output;

        Assert.Equal("", output.Author);
    }

    // ----- the request ----------------------------------------------------------------------------------------

    [Fact]
    public async Task The_poll_asks_for_open_issues_newest_first_signed_with_the_stored_token()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null, """{ "project": "group/project", "max_issues": 25 }""");

        var request = Assert.Single(project.GitLab.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://gitlab.com/api/v4/projects/group%2Fproject/issues?state=opened&order_by=created_at&sort=desc&per_page=25",
            request.Uri.OriginalString);
        Assert.Equal($"Bearer {GitLabCalls.Token}", request.Authorization);
    }

    [Fact]
    public async Task Without_max_issues_a_page_holds_twenty_issues()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null);

        Assert.Equal("20", Assert.Single(project.GitLab.Requests).Query("per_page"));
    }

    [Fact]
    public async Task A_project_given_as_group_slash_project_appears_URL_encoded_exactly_once_in_the_request_path()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null, """{ "project": "my-group/my.project" }""");

        var request = Assert.Single(project.GitLab.Requests);
        Assert.Equal("/api/v4/projects/my-group%2Fmy.project/issues", request.Path);
        Assert.DoesNotContain("%25", request.Uri.OriginalString);
    }

    [Fact]
    public async Task A_project_in_nested_subgroups_has_every_slash_encoded()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null, """{ "project": "group/subgroup/project" }""");

        Assert.Equal("/api/v4/projects/group%2Fsubgroup%2Fproject/issues", Assert.Single(project.GitLab.Requests).Path);
    }

    [Fact]
    public async Task A_numeric_project_id_appears_as_is_in_the_request_path()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null, """{ "project": "12345" }""");

        Assert.Equal("/api/v4/projects/12345/issues", Assert.Single(project.GitLab.Requests).Path);
    }

    [Fact]
    public async Task The_next_pages_keep_the_encoded_project_and_add_only_the_page_number()
    {
        var project = new FakeProject();
        project.Add(1);
        const string parameters = """{ "project": "group/project", "max_issues": 1 }""";
        var seeded = await Poll(project.GitLab, cursor: null, parameters);
        project.Add(2);
        project.GitLab.Requests.Clear();

        await Poll(project.GitLab, seeded.NextCursor, parameters);

        Assert.Equal(
            [
                "https://gitlab.com/api/v4/projects/group%2Fproject/issues?state=opened&order_by=created_at&sort=desc&per_page=1",
                "https://gitlab.com/api/v4/projects/group%2Fproject/issues?state=opened&order_by=created_at&sort=desc&per_page=1&page=2",
            ],
            project.GitLab.Requests.Select(r => r.Uri.OriginalString));
    }

    [Fact]
    public async Task A_self_managed_instance_is_called_at_its_own_root()
    {
        var project = new FakeProject();

        await Poll(project.GitLab, cursor: null, options: new GitLabOptions("https://git.example.com/gitlab/"));

        Assert.StartsWith(
            "https://git.example.com/gitlab/api/v4/projects/group%2Fproject/issues?",
            Assert.Single(project.GitLab.Requests).Uri.OriginalString);
    }

    // ----- parameters -----------------------------------------------------------------------------------------

    [Fact]
    public void The_trigger_polls_every_minute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), new NewIssueTrigger(new FakeProject().GitLab, new GitLabOptions(null)).DefaultPollInterval);
    }

    [Fact]
    public void The_node_has_its_published_type_and_service()
    {
        var trigger = new NewIssueTrigger(new FakeProject().GitLab, new GitLabOptions(null));

        Assert.Equal("gitlab.new_issue", trigger.Type);
        Assert.Equal("gitlab", trigger.ServiceId);
        Assert.Equal(NodeKind.Trigger, trigger.Kind);
    }

    [Theory]
    [InlineData("""{ "project": "12345" }""")]
    [InlineData("""{ "project": "group/project" }""")]
    [InlineData("""{ "project": "group/sub-group/my_project.v2", "max_issues": 100 }""")]
    [InlineData("""{ "project": "_group/_project", "max_issues": 1 }""")]
    public void A_project_given_as_a_numeric_id_or_a_path_is_accepted(string parameters)
    {
        var trigger = new NewIssueTrigger(new FakeProject().GitLab, new GitLabOptions(null));

        Assert.Empty(trigger.Validate(JsonDocument.Parse(parameters).RootElement));
    }

    [Theory]
    [InlineData("{}", "project", ValidationCodes.MissingField)]
    [InlineData("""{ "project": "" }""", "project", ValidationCodes.EmptyValue)]
    [InlineData("""{ "project": "   " }""", "project", ValidationCodes.EmptyValue)]
    [InlineData("""{ "project": "project" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "/group/project" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group//project" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/pro ject" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/project/" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/.." }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "../project" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "-group/project" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group%2Fproject" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/project?x=1" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "1234567890123456789" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "12a" }""", "project", ValidationCodes.BadFormat)]
    [InlineData("""{ "project": "group/project", "max_issues": 0 }""", "max_issues", ValidationCodes.OutOfRange)]
    [InlineData("""{ "project": "group/project", "max_issues": 101 }""", "max_issues", ValidationCodes.OutOfRange)]
    [InlineData("""{ "project": "group/project", "max_issues": -5 }""", "max_issues", ValidationCodes.OutOfRange)]
    public void Bad_parameters_are_rejected_at_save_time(string parameters, string path, string code)
    {
        var trigger = new NewIssueTrigger(new FakeProject().GitLab, new GitLabOptions(null));

        var error = Assert.Single(trigger.Validate(JsonDocument.Parse(parameters).RootElement));

        Assert.Equal(path, error.Path);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Parameters_that_turn_out_wrong_at_run_time_fail_permanently_and_call_nothing()
    {
        var project = new FakeProject();

        // A {{ reference }} resolved to something that is not a project, say.
        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(project.GitLab, cursor: null, """{ "project": "not a project" }"""));

        Assert.Equal(ValidationCodes.InvalidParams, error.Code);
        Assert.Empty(project.GitLab.Requests);
    }

    // ----- the connection -------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_a_connection_the_poll_fails_with_not_connected_and_calls_nothing()
    {
        var project = new FakeProject();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(project.GitLab, cursor: null, connection: new NotConnected()));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(project.GitLab.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_token_fails_with_not_connected_and_calls_nothing(string token)
    {
        var project = new FakeProject();

        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Poll(project.GitLab, cursor: null, connection: new Connected(token)));

        Assert.Equal("not_connected", error.Code);
        Assert.Empty(project.GitLab.Requests);
    }

    [Fact]
    public async Task A_provider_that_is_down_stays_transient_instead_of_failing_the_run()
    {
        var project = new FakeProject();

        await Assert.ThrowsAsync<TransientNodeException>(
            () => Poll(project.GitLab, cursor: null, connection: new ProviderDown()));

        Assert.Empty(project.GitLab.Requests);
    }
}
