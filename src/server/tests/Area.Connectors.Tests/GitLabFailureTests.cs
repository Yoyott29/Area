using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Tests;

/// <summary>How a GitLab answer that is not a success becomes a permanent or a transient failure, for both nodes.</summary>
public class GitLabFailureTests
{
    private static Task<PollResult> Poll(IHttpClientFactory gitlab) => GitLabCalls.Poll(gitlab, cursor: null);

    private static Task Comment(IHttpClientFactory gitlab) => GitLabCalls.Comment(gitlab);

    private static FakeGitLab Answering(HttpStatusCode status, string message = "failure") =>
        new(_ => FakeGitLab.Error(status, message));

    private static FakeGitLab RateLimited(TimeSpan? retryAfter)
    {
        return new FakeGitLab(_ =>
        {
            var response = FakeGitLab.Error(HttpStatusCode.TooManyRequests, "Retry later");
            if (retryAfter is { } delay)
            {
                response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
            }
            return response;
        });
    }

    // ----- 401, 403, 404 --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_401_is_the_reconnect_signal()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(Answering(HttpStatusCode.Unauthorized)));

        Assert.Equal("gitlab_unauthorized", error.Code);
        Assert.Contains("HTTP 401", error.Message);
        Assert.Contains("Connect GitLab again", error.Message);
    }

    [Fact]
    public async Task A_401_on_a_note_is_the_same_reconnect_signal()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Comment(Answering(HttpStatusCode.Unauthorized)));

        Assert.Equal("gitlab_unauthorized", error.Code);
        Assert.Contains("Connect GitLab again", error.Message);
    }

    [Fact]
    public async Task A_403_is_the_same_reconnect_signal_and_names_the_read_api_scope()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(Answering(HttpStatusCode.Forbidden)));

        Assert.Equal("gitlab_unauthorized", error.Code);
        Assert.Contains("HTTP 403", error.Message);
        Assert.Contains("the read_api scope", error.Message);
        Assert.Contains("Connect GitLab again", error.Message);
    }

    [Fact]
    public async Task A_403_on_a_note_is_the_same_reconnect_signal_and_names_the_api_scope()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Comment(Answering(HttpStatusCode.Forbidden)));

        Assert.Equal("gitlab_unauthorized", error.Code);
        Assert.Contains("HTTP 403", error.Message);
        Assert.Contains("the api scope", error.Message);
        Assert.Contains("Connect GitLab again", error.Message);
    }

    [Fact]
    public async Task A_404_says_the_project_is_not_visible_to_this_token()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(Answering(HttpStatusCode.NotFound)));

        Assert.Equal("gitlab_not_found", error.Code);
        Assert.Contains("GitLab project group/project", error.Message);
        Assert.Contains("is not visible to this token", error.Message);
    }

    [Fact]
    public async Task A_404_on_a_note_names_the_project_and_the_issue_and_says_it_is_not_visible_to_this_token()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Comment(Answering(HttpStatusCode.NotFound)));

        Assert.Equal("gitlab_not_found", error.Code);
        Assert.Contains("GitLab project group/project or its issue #7", error.Message);
        Assert.Contains("is not visible to this token", error.Message);
    }

    [Fact]
    public async Task A_401_does_not_quote_the_token_or_the_body()
    {
        var gitlab = Answering(HttpStatusCode.Unauthorized, "echo of the request");

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(gitlab));

        Assert.DoesNotContain(GitLabCalls.Token, error.Message);
        Assert.DoesNotContain("echo of the request", error.Message);
    }

    // ----- 429 and 5xx ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_429_is_transient_and_carries_the_Retry_After_delay()
    {
        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(RateLimited(TimeSpan.FromSeconds(30))));

        Assert.Equal(TimeSpan.FromSeconds(30), error.RetryAfter);
        Assert.Contains("429", error.Message);
    }

    [Fact]
    public async Task A_429_on_a_note_is_transient_and_carries_the_Retry_After_delay()
    {
        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Comment(RateLimited(TimeSpan.FromSeconds(45))));

        Assert.Equal(TimeSpan.FromSeconds(45), error.RetryAfter);
    }

    [Fact]
    public async Task A_429_without_Retry_After_is_transient_with_no_delay()
    {
        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(RateLimited(retryAfter: null)));

        Assert.Null(error.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Server_errors_are_transient_even_with_an_html_body(HttpStatusCode status)
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json("<html>gateway</html>", status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gitlab));
    }

    [Fact]
    public async Task A_server_error_on_a_note_is_transient()
    {
        await Assert.ThrowsAsync<TransientNodeException>(() => Comment(Answering(HttpStatusCode.BadGateway)));
    }

    // ----- any other status -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.MethodNotAllowed)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task Any_other_client_error_is_a_permanent_rejection_quoting_the_status_and_the_answer(HttpStatusCode status)
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(Answering(status, "the reason")));

        Assert.Equal("gitlab_rejected", error.Code);
        Assert.Contains($"HTTP {(int)status}", error.Message);
        Assert.Contains("the reason", error.Message);
    }

    [Fact]
    public async Task A_note_GitLab_refuses_as_unprocessable_is_a_permanent_rejection()
    {
        var error = await Assert.ThrowsAsync<PermanentNodeException>(
            () => Comment(Answering(HttpStatusCode.UnprocessableEntity, "Body is blank")));

        Assert.Equal("gitlab_rejected", error.Code);
        Assert.Contains("Body is blank", error.Message);
    }

    // ----- no answer, or one that is not what GitLab says -----------------------------------------------------

    [Fact]
    public async Task An_unreachable_GitLab_is_transient()
    {
        var gitlab = new FakeGitLab(_ => throw new HttpRequestException("Connection refused"));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gitlab));

        Assert.Contains("could not be reached", error.Message);
    }

    [Fact]
    public async Task An_unreachable_GitLab_is_transient_for_a_note_too()
    {
        var gitlab = new FakeGitLab(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Comment(gitlab));
    }

    [Fact]
    public async Task A_timeout_is_transient()
    {
        var gitlab = new FakeGitLab(_ => throw new TaskCanceledException("The request timed out."));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gitlab));

        Assert.Contains("did not answer in time", error.Message);
    }

    [Fact]
    public async Task A_poll_the_engine_cancels_is_not_reported_as_a_transient_failure()
    {
        var gitlab = new FakeProject().GitLab;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => GitLabCalls.Poll(gitlab, cursor: null, ct: cancelled.Token));
    }

    [Fact]
    public async Task A_body_that_is_not_JSON_is_transient_and_quoted_truncated()
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json("<html>proxy error " + new string('x', 1000) + "</html>"));

        var error = await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gitlab));

        Assert.Contains("<html>proxy error", error.Message);
        Assert.Contains("...", error.Message);
        Assert.True(error.Message.Length < 500);
    }

    [Fact]
    public async Task A_note_answer_that_is_not_JSON_is_transient()
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json("<html>proxy error</html>", HttpStatusCode.Created));

        await Assert.ThrowsAsync<TransientNodeException>(() => Comment(gitlab));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "message": "an object, not a list" }""")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    public async Task A_list_that_is_not_a_JSON_array_is_transient(string body)
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json(body));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(gitlab));
    }

    [Theory]
    [InlineData("""[ { "title": "no id" } ]""")]
    [InlineData("""[ { "id": 11 } ]""")]
    [InlineData("""[ { "id": 0, "iid": 1 } ]""")]
    [InlineData("""[ { "id": "eleven", "iid": 1 } ]""")]
    public async Task An_issue_without_a_usable_id_and_iid_is_transient(string body)
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json(body));

        await Assert.ThrowsAsync<TransientNodeException>(() => GitLabCalls.Poll(gitlab, JsonDocument.Parse("10").RootElement));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "body": "x" }""")]
    [InlineData("""{ "id": 0 }""")]
    [InlineData("[]")]
    public async Task A_note_answer_without_a_usable_id_is_transient(string body)
    {
        var gitlab = new FakeGitLab(_ => FakeGitLab.Json(body, HttpStatusCode.Created));

        await Assert.ThrowsAsync<TransientNodeException>(() => Comment(gitlab));
    }
}
