using System.Net;
using Area.Abstractions;
using Area.Connectors.GitHub;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static Area.Connectors.GitHub.Tests.Host;

namespace Area.Connectors.GitHub.Tests;

/// <summary>Which token the two nodes send: the user's grant, else GITHUB_TOKEN, else none.</summary>
public class UserGrantTests
{
    private const string Created = """{ "html_url": "https://github.com/o/r/issues/7#issuecomment-1" }""";

    [Fact]
    public async Task The_users_grant_wins_over_the_deployment_token()
    {
        var trigger = new FakeHandler(HttpStatusCode.OK, "[]");
        var reaction = new FakeHandler(HttpStatusCode.Created, Created);

        await Poll(Create(trigger, token: "ghp_deployment"), connection: new Granted("gho_user"));
        await CommentIssueReactionTests.Run(
            CommentIssueReactionTests.Create(reaction, token: "ghp_deployment"), connection: new Granted("gho_user"));

        Assert.Equal("Bearer gho_user", Assert.Single(trigger.Sent).Authorization);
        Assert.Equal("Bearer gho_user", Assert.Single(reaction.Sent).Authorization);
    }

    [Fact]
    public async Task A_user_without_a_grant_falls_back_to_the_deployment_token()
    {
        var trigger = new FakeHandler(HttpStatusCode.OK, "[]");
        var reaction = new FakeHandler(HttpStatusCode.Created, Created);

        await Poll(Create(trigger, token: "ghp_deployment"), connection: new Refusing("not_connected"));
        await CommentIssueReactionTests.Run(
            CommentIssueReactionTests.Create(reaction, token: "ghp_deployment"), connection: new Refusing("not_connected"));

        Assert.Equal("Bearer ghp_deployment", Assert.Single(trigger.Sent).Authorization);
        Assert.Equal("Bearer ghp_deployment", Assert.Single(reaction.Sent).Authorization);
    }

    [Fact]
    public async Task Without_a_grant_or_a_deployment_token_the_call_is_anonymous()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Poll(Create(handler, token: null), connection: new Refusing("not_connected"));

        Assert.Null(Assert.Single(handler.Sent).Authorization);
    }

    [Theory]
    [InlineData("reconnect_required")]
    [InlineData("connection_refused")]
    public async Task A_grant_that_cannot_be_used_stops_the_step_instead_of_switching_token(string code)
    {
        var trigger = new FakeHandler(HttpStatusCode.OK, "[]");
        var reaction = new FakeHandler(HttpStatusCode.Created, Created);

        var poll = await Assert.ThrowsAsync<PermanentNodeException>(() =>
            Poll(Create(trigger, token: "ghp_deployment"), connection: new Refusing(code)));
        var comment = await Assert.ThrowsAsync<PermanentNodeException>(() => CommentIssueReactionTests.Run(
            CommentIssueReactionTests.Create(reaction, token: "ghp_deployment"), connection: new Refusing(code)));

        Assert.Equal((code, code), (poll.Code, comment.Code));
        Assert.Empty(trigger.Sent);
        Assert.Empty(reaction.Sent);
    }

    [Fact]
    public async Task A_provider_that_cannot_refresh_now_is_retried_later_with_the_same_grant()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "[]");

        await Assert.ThrowsAsync<TransientNodeException>(() =>
            Poll(Create(handler, token: "ghp_deployment"), connection: new Unreachable()));

        Assert.Empty(handler.Sent);
    }

    [Fact]
    public async Task A_refused_user_grant_is_permanent_for_the_trigger_and_names_the_path_not_the_token()
    {
        var trigger = Create(new FakeHandler(HttpStatusCode.Unauthorized), token: "ghp_deployment");

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() =>
            Poll(trigger, connection: new Granted("gho_user")));

        Assert.Equal("github_unauthorized", error.Code);
        Assert.Contains("compte GitHub connecté", error.Message);
        Assert.DoesNotContain("gho_user", error.Message);
    }

    [Theory]
    [InlineData("ghp_deployment", true)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void The_deployment_credential_is_declared_only_when_github_token_is_set(string? token, bool declared)
    {
        var services = new ServiceCollection();
        services.AddGitHubConnector(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GITHUB_TOKEN"] = token }).Build());

        var credentials = services.BuildServiceProvider().GetServices<DeploymentCredential>();

        Assert.Equal(declared ? [new DeploymentCredential("github")] : [], credentials);
    }

    private sealed class Granted(string token) : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult(token);
    }

    private sealed class Refusing(string code) : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
            throw new PermanentNodeException(code, "No usable GitHub connection.");
    }

    private sealed class Unreachable : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
            throw new TransientNodeException("The provider could not be reached.");
    }
}
