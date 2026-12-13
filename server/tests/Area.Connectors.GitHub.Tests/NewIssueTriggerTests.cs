using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.GitHub;
using static Area.Connectors.GitHub.Tests.Host;

namespace Area.Connectors.GitHub.Tests;

public class NewIssueTriggerTests
{
    [Fact]
    public async Task The_first_poll_seeds_the_cursor_and_fires_nothing()
    {
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(300, 3), Issue(200, 2), Issue(100, 1))));

        var seeded = await Poll(trigger);

        // An issue somebody opened before the workflow existed is not news to it: the first poll only
        // records where the repository stands.
        Assert.Empty(seeded.Events);
        Assert.Equal(300, seeded.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task An_issue_opened_after_the_first_poll_fires_once()
    {
        var seeded = await Poll(Create(new FakeHandler(HttpStatusCode.OK, List(Issue(300, 3)))));

        var opened = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(400, 4), Issue(300, 3))));
        var fired = await Poll(opened, seeded.NextCursor);
        var again = await Poll(opened, fired.NextCursor);

        Assert.Equal("400", Assert.Single(fired.Events).Key);
        Assert.Equal(4, ((NewIssueOutput)fired.Events[0].Output).Number);
        Assert.Equal(400, fired.NextCursor!.Value.GetInt64());
        Assert.Empty(again.Events);
    }

    [Fact]
    public async Task Second_poll_with_the_stored_cursor_fires_nothing_when_the_list_is_unchanged()
    {
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(300, 3), Issue(200, 2))));
        var first = await Poll(trigger);

        var second = await Poll(trigger, first.NextCursor);

        Assert.Empty(second.Events);
        Assert.Equal(300, second.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task A_higher_id_fires_exactly_once_and_moves_the_cursor()
    {
        var cursor = JsonSerializer.SerializeToElement(300L);
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(400, 4), Issue(300, 3))));

        var result = await Poll(trigger, cursor);
        var again = await Poll(trigger, result.NextCursor);

        Assert.Equal("400", Assert.Single(result.Events).Key);
        Assert.Equal(400, result.NextCursor!.Value.GetInt64());
        Assert.Empty(again.Events);
    }

    [Fact]
    public async Task Several_new_issues_fire_oldest_first_and_the_cursor_is_the_highest_id()
    {
        var cursor = JsonSerializer.SerializeToElement(100L);
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(500, 5), Issue(300, 3), Issue(400, 4), Issue(100, 1))));

        var result = await Poll(trigger, cursor);

        Assert.Equal(["300", "400", "500"], result.Events.Select(e => e.Key));
        Assert.Equal(500, result.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task Output_publishes_number_title_url_author_and_label_names()
    {
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(300, 3, ["urgent", "bug"]))));

        var output = (NewIssueOutput)Assert.Single((await Poll(trigger, JsonSerializer.SerializeToElement(299L))).Events).Output;

        Assert.Equal(3, output.Number);
        Assert.Equal("Issue 3", output.Title);
        Assert.Equal("https://github.com/octo/demo/issues/3", output.Url);
        Assert.Equal("alice", output.Author);
        Assert.Equal(["urgent", "bug"], output.Labels);
        Assert.Equal(
            ["number", "title", "url", "author", "labels"],
            JsonSerializer.SerializeToNode(output, NodeJson.Options)!.AsObject().Select(p => p.Key));
        Assert.IsType<JsonArray>(JsonSerializer.SerializeToNode(output, NodeJson.Options)!["labels"]);
    }

    [Fact]
    public async Task Pull_requests_are_not_issues()
    {
        // The pull request carries the highest id: were it counted, it would fire and 300 would not.
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, List(Issue(400, 4, pullRequest: true), Issue(300, 3))));

        var result = await Poll(trigger, JsonSerializer.SerializeToElement(200L));

        Assert.Equal("300", Assert.Single(result.Events).Key);
        Assert.Equal(300, result.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task An_empty_repository_stores_cursor_zero_so_the_first_issue_fires_later()
    {
        var empty = await Poll(Create(new FakeHandler(HttpStatusCode.OK, "[]")));
        var later = await Poll(Create(new FakeHandler(HttpStatusCode.OK, List(Issue(20, 2), Issue(10, 1)))), empty.NextCursor);

        Assert.Empty(empty.Events);
        Assert.Equal(0, empty.NextCursor!.Value.GetInt64());
        Assert.Equal(["10", "20"], later.Events.Select(e => e.Key));
    }

    [Fact]
    public async Task Asks_the_issues_endpoint_of_the_repository_with_the_github_headers()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Poll(Create(handler));

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(
            "https://api.github.com/repos/octo/demo/issues?state=open&per_page=20&sort=created&direction=desc",
            sent.Uri.ToString());
        Assert.Equal("application/vnd.github+json", sent.Accept);
        Assert.Equal("area-server", sent.UserAgent);
    }

    [Fact]
    public async Task Sends_the_token_as_a_bearer_when_one_is_configured()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Poll(Create(handler, token: "ghp_test"));

        Assert.Equal("Bearer ghp_test", Assert.Single(handler.Sent).Authorization);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Sends_no_authorization_without_a_token(string? token)
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Poll(Create(handler, token));

        Assert.Null(Assert.Single(handler.Sent).Authorization);
    }
}
