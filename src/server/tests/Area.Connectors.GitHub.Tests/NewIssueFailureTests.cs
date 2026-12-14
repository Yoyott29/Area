using System.Net;
using Area.Abstractions;
using static Area.Connectors.GitHub.Tests.Host;

namespace Area.Connectors.GitHub.Tests;

public class NewIssueFailureTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_server_error_or_a_refused_token_is_transient(HttpStatusCode status)
    {
        var trigger = Create(new FakeHandler(status));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(trigger));
    }

    [Fact]
    public async Task A_403_that_is_a_rate_limit_is_transient()
    {
        var trigger = Create(new FakeHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.Add("X-RateLimit-Remaining", "0");
            return response;
        }));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(trigger));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_missing_or_private_repository_is_permanent(HttpStatusCode status)
    {
        var trigger = Create(new FakeHandler(status));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => Poll(trigger));
        Assert.Equal("repository_unavailable", error.Code);
    }

    [Fact]
    public async Task A_network_failure_is_transient()
    {
        var trigger = Create(new FakeHandler(_ => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(trigger));
    }

    [Fact]
    public async Task A_body_that_is_not_a_list_of_issues_is_transient()
    {
        var trigger = Create(new FakeHandler(HttpStatusCode.OK, "<html>maintenance</html>"));

        await Assert.ThrowsAsync<TransientNodeException>(() => Poll(trigger));
    }
}
