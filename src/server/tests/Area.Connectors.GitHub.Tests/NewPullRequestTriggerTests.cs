using System.Net;
using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.GitHub;
using static Area.Connectors.GitHub.Tests.Host;

namespace Area.Connectors.GitHub.Tests;

public class NewPullRequestTriggerTests
{
    [Fact]
    public async Task The_first_poll_seeds_the_cursor_and_fires_nothing()
    {
        var trigger = CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(300, 3), PullRequest(200, 2))));

        var seeded = await Poll(trigger);

        Assert.Empty(seeded.Events);
        Assert.Equal(300, seeded.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task A_pull_request_fires_once_however_many_polls_still_list_it()
    {
        var seeded = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(300, 3)))));
        var opened = CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(400, 4), PullRequest(300, 3))));

        var fired = await Poll(opened, seeded.NextCursor);
        var second = await Poll(opened, fired.NextCursor);
        var third = await Poll(opened, second.NextCursor);

        Assert.Equal("400", Assert.Single(fired.Events).Key);
        Assert.Empty(second.Events);
        Assert.Empty(third.Events);
        Assert.Equal(400, third.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task A_pull_request_closed_then_reopened_does_not_fire_again()
    {
        var cursor = JsonSerializer.SerializeToElement(300L);
        var fired = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(400, 4), PullRequest(300, 3)))), cursor);

        // Closed: the open list no longer shows it, and the cursor must not step back.
        var closed = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(300, 3)))), fired.NextCursor);
        // Reopened: same id as before, so it is not news.
        var reopened = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(400, 4), PullRequest(300, 3)))), closed.NextCursor);

        Assert.Single(fired.Events);
        Assert.Empty(closed.Events);
        Assert.Equal(400, closed.NextCursor!.Value.GetInt64());
        Assert.Empty(reopened.Events);
    }

    [Fact]
    public async Task Several_new_pull_requests_fire_oldest_first_and_the_cursor_is_the_highest_id()
    {
        var trigger = CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK,
            List(PullRequest(500, 5), PullRequest(300, 3), PullRequest(400, 4), PullRequest(100, 1))));

        var result = await Poll(trigger, JsonSerializer.SerializeToElement(100L));

        Assert.Equal(["300", "400", "500"], result.Events.Select(e => e.Key));
        Assert.Equal(500, result.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task An_empty_repository_stores_cursor_zero_so_the_first_pull_request_fires_later()
    {
        var empty = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, "[]")));
        var later = await Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(10, 1)))), empty.NextCursor);

        Assert.Empty(empty.Events);
        Assert.Equal(0, empty.NextCursor!.Value.GetInt64());
        Assert.Equal("10", Assert.Single(later.Events).Key);
    }

    [Fact]
    public async Task Output_publishes_number_title_url_author_branches_and_draft()
    {
        var trigger = CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, List(PullRequest(300, 3, draft: true))));

        var output = (NewPullRequestOutput)Assert.Single((await Poll(trigger, JsonSerializer.SerializeToElement(299L))).Events).Output;

        Assert.Equal(3, output.Number);
        Assert.Equal("Pull request 3", output.Title);
        Assert.Equal("https://github.com/octo/demo/pull/3", output.Url);
        Assert.Equal("bob", output.Author);
        Assert.Equal("feature-3", output.HeadBranch);
        Assert.Equal("main", output.BaseBranch);
        Assert.True(output.Draft);
        Assert.Equal(
            ["number", "title", "url", "author", "head_branch", "base_branch", "draft"],
            JsonSerializer.SerializeToNode(output, NodeJson.Options)!.AsObject().Select(p => p.Key));
        Assert.Equal(JsonValueKind.True, JsonSerializer.SerializeToNode(output, NodeJson.Options)!["draft"]!.GetValueKind());
    }

    [Fact]
    public async Task Asks_the_pulls_endpoint_with_the_server_token_and_the_github_headers()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Poll(CreatePullRequestTrigger(handler, token: "ghp_test"));

        var sent = Assert.Single(handler.Sent);
        Assert.Equal(
            "https://api.github.com/repos/octo/demo/pulls?state=open&per_page=20&sort=created&direction=desc",
            sent.Uri.ToString());
        Assert.Equal("Bearer ghp_test", sent.Authorization);
        Assert.Equal("application/vnd.github+json", sent.Accept);
        Assert.Equal("area-server", sent.UserAgent);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_missing_or_private_repository_is_permanent(HttpStatusCode status)
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(CreatePullRequestTrigger(new FakeHandler(status))));

        Assert.Equal("repository_unavailable", error.Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_server_error_or_a_rate_limit_is_transient(HttpStatusCode status)
    {
        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(CreatePullRequestTrigger(new FakeHandler(status))));
    }

    [Fact]
    public async Task A_body_that_is_not_a_list_of_pull_requests_is_transient()
    {
        var error = await Assert.ThrowsAsync<TransientNodeException>(
            () => Poll(CreatePullRequestTrigger(new FakeHandler(HttpStatusCode.OK, "<html>maintenance</html>"))));

        Assert.Contains("pull requests", error.Message);
    }
}
