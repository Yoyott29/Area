using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using Area.Abstractions;
using Area.Api.Endpoints;
using Area.Connectors.GitHub;
using Area.Engine.Runs;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Api.Tests;

/// <summary>
/// GitHub as a per-user OAuth2 service: the provider's documented endpoints for the consent page, the fake
/// provider for the token and userinfo calls, and a fake GitHub API behind the nodes. One host has the
/// GitHub OAuth App configured; the other has only GITHUB_TOKEN, as the demo runs.
/// </summary>
[Trait("Category", "Integration")]
public sealed class GitHubConnectionTests : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private const string DeploymentToken = "ghp_deployment_token";
    private const string UserToken = "gho_user_token";
    private const string Repository = """{ "owner": "octo", "repo": "demo", "issue_number": 7, "body": "Merci" }""";

    private readonly FakeGitHubApi _gitHub = new();
    private readonly LogRecorder _logs = new();
    private readonly OAuthTestHost _host;
    private readonly OAuthTestHost _demo;

    public GitHubConnectionTests(ApiDatabaseFixture api)
    {
        _host = new OAuthTestHost(api, host =>
        {
            host.UseSetting("Area:OAuth:github:ClientId", "github-client")
                .UseSetting("Area:OAuth:github:ClientSecret", "github-secret")
                .UseSetting("Area:OAuth:github:RedirectUri", FakeOAuthServer.RedirectUri)
                .UseSetting("Area:OAuth:github:TokenEndpoint", FakeOAuthServer.TokenUrl)
                .UseSetting("Area:OAuth:github:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl);
            Common(host);
        });
        _demo = new OAuthTestHost(api, Common);
        _host.Provider.OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { access_token = UserToken, refresh_token = "ghr_refresh", expires_in = 28800, scope = "public_repo" }));
        _host.Provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { login = "octocat", id = 1, email = "octocat@example.com" }));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _host.Factory.DisposeAsync();
        await _demo.Factory.DisposeAsync();
    }

    [Fact]
    public async Task Start_sends_the_user_to_github_with_a_state_and_a_pkce_challenge()
    {
        var (client, userId) = await _host.LoggedInAsync();

        var (state, url) = await OAuthTestHost.StartAsync(client, "github");

        var query = HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("https://github.com/login/oauth/authorize", url.GetLeftPart(UriPartial.Path));
        Assert.Equal("github-client", query["client_id"]);
        Assert.Equal("public_repo", query["scope"]);
        Assert.Equal(FakeOAuthServer.RedirectUri, query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.DoesNotContain("github-secret", url.ToString());
        await using var db = _host.NewDb();
        var saved = await db.OAuthStates.SingleAsync(s => s.State == state);
        Assert.Equal(userId, saved.UserId);
        Assert.Equal("github", saved.ServiceId);
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(saved.CodeVerifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(challenge, query["code_challenge"]);
    }

    [Fact]
    public async Task A_good_callback_stores_the_github_login_and_the_token_encrypted()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");
        await using var db = _host.NewDb();
        var verifier = (await db.OAuthStates.SingleAsync(s => s.State == state)).CodeVerifier;

        var response = await _host.CallbackAsync($"code=the-code&state={state}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(UserToken, await response.Content.ReadAsStringAsync());
        Assert.Equal(verifier, Assert.Single(_host.Provider.TokenCalls).Form["code_verifier"]);
        var userInfo = Assert.Single(_host.Provider.Calls, c => c.Path == "/userinfo");
        Assert.Equal($"Bearer {UserToken}", userInfo.Authorization);
        Assert.Equal("area-server", userInfo.UserAgent);
        var row = await db.UserServices.SingleAsync(s => s.UserId == userId);
        Assert.Equal(("github", "octocat", "active"), (row.ServiceId, row.ExternalAccount, row.Status));
        var (access, refresh, _) = await _host.RawTokensAsync(userId, "github");
        Assert.DoesNotContain(UserToken, Encoding.Latin1.GetString(access));
        Assert.DoesNotContain("ghr_refresh", Encoding.Latin1.GetString(refresh!));
    }

    [Fact]
    public async Task A_consent_the_user_refused_is_rejected_and_stores_nothing()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");

        var response = await _host.CallbackAsync($"error=access_denied&state={state}");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.Forbidden, "access_denied");
        await _host.AssertNothingStoredAsync(userId, state);
        Assert.Empty(_host.Provider.Calls);
    }

    [Fact]
    public async Task A_replayed_callback_is_rejected_and_the_code_is_traded_once()
    {
        var (client, _) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");

        var first = await _host.CallbackAsync($"code=abc&state={state}");
        var replay = await _host.CallbackAsync($"code=abc&state={state}");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await OAuthTestHost.AssertProblem(replay, HttpStatusCode.BadRequest, "invalid_callback");
        Assert.Single(_host.Provider.TokenCalls);
    }

    [Fact]
    public async Task A_code_github_refuses_is_an_invalid_grant()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");
        // GitHub answers a bad code with a 200 whose body names the error.
        _host.Provider.OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { error = "bad_verification_code", error_description = "The code passed is incorrect or expired." }));

        var response = await _host.CallbackAsync($"code=stale&state={state}");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.BadRequest, "invalid_grant");
        await _host.AssertNothingStoredAsync(userId, state);
    }

    [Fact]
    public async Task An_expired_github_token_is_refreshed_once_and_the_new_one_is_reused()
    {
        var (_, userId) = await SeedAsync(DateTimeOffset.UtcNow.AddMinutes(-1));
        _host.Provider.OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { access_token = "gho_fresh", refresh_token = "ghr_next", expires_in = 28800 }));

        var first = await TokensAsync(userId);
        var second = await TokensAsync(userId);

        Assert.Equal(("gho_fresh", "gho_fresh"), (first, second));
        var refresh = Assert.Single(_host.Provider.TokenCalls);
        Assert.Equal("refresh_token", refresh.Form["grant_type"]);
        Assert.Equal("ghr_refresh", refresh.Form["refresh_token"]);
        Assert.Equal("github-client", refresh.Form["client_id"]);
    }

    [Fact]
    public async Task A_refresh_token_github_refuses_flags_the_connection_and_the_nodes_do_not_switch_token()
    {
        var (client, userId) = await SeedAsync(DateTimeOffset.UtcNow.AddMinutes(-1));
        _host.Provider.OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { error = "bad_refresh_token" }));

        var error = await Assert.ThrowsAsync<PermanentNodeException>(() => PollAsync(_host, userId));

        Assert.Equal("reconnect_required", error.Code);
        Assert.Empty(_gitHub.Sent);
        var github = await StatusAsync(client, "github");
        Assert.Equal(("needs_reconnect", "none"), (github.Status, github.Credential));
    }

    [Fact]
    public async Task The_nodes_use_the_users_grant_and_the_status_says_so()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var before = await StatusAsync(client, "github");
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");
        (await _host.CallbackAsync($"code=abc&state={state}")).EnsureSuccessStatusCode();

        await PollAsync(_host, userId);
        await CommentAsync(_host, userId);

        Assert.Equal(("not_connected", "deployment_token", true), (before.Status, before.Credential, before.Connectable));
        var after = await StatusAsync(client, "github");
        Assert.Equal(("connected", "user_grant", "octocat"), (after.Status, after.Credential, after.ExternalAccount));
        Assert.All(_gitHub.Sent, sent => Assert.Equal($"Bearer {UserToken}", sent.Authorization));
        Assert.Equal(2, _gitHub.Sent.Count);
    }

    [Fact]
    public async Task A_refused_user_grant_names_the_connected_account_and_never_the_token()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "github");
        (await _host.CallbackAsync($"code=abc&state={state}")).EnsureSuccessStatusCode();
        _gitHub.Status = HttpStatusCode.Unauthorized;

        var poll = await Assert.ThrowsAsync<PermanentNodeException>(() => PollAsync(_host, userId));
        var comment = await Assert.ThrowsAsync<PermanentNodeException>(() => CommentAsync(_host, userId));

        foreach (var error in new[] { poll, comment })
        {
            Assert.Equal("github_unauthorized", error.Code);
            Assert.Contains("compte GitHub connecté", error.Message);
            Assert.DoesNotContain(UserToken, error.Message);
        }
        Assert.DoesNotContain(_logs.Messages(), m => m.Contains(UserToken) || m.Contains("ghr_refresh"));
    }

    [Fact]
    public async Task Without_github_oauth_credentials_the_demo_runs_on_the_deployment_token()
    {
        var (client, userId) = await _demo.LoggedInAsync();

        var start = await client.GetAsync("/connections/github/start");
        await PollAsync(_demo, userId);
        await CommentAsync(_demo, userId);

        await OAuthTestHost.AssertProblem(start, HttpStatusCode.NotFound, "service_not_connectable");
        var github = await StatusAsync(client, "github");
        Assert.Equal((false, "not_connected", "deployment_token"), (github.Connectable, github.Status, github.Credential));
        Assert.Null(github.ExternalAccount);
        Assert.All(_gitHub.Sent, sent => Assert.Equal($"Bearer {DeploymentToken}", sent.Authorization));
        Assert.Equal(2, _gitHub.Sent.Count);
        Assert.DoesNotContain(_logs.Messages(), m => m.Contains(DeploymentToken));
    }

    [Fact]
    public async Task The_status_lists_every_oauth2_service_and_needs_a_logged_in_user()
    {
        var (client, _) = await _demo.LoggedInAsync();

        var anonymous = await _demo.Factory.CreateClient().GetAsync("/connections");
        var listed = await client.GetFromJsonAsync<List<ConnectionStatusResponse>>("/connections");

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(["github", "gitlab", "gmail", "notion", "slack"], listed!.Select(s => s.ServiceId).Order());
        var gmail = Assert.Single(listed!, s => s.ServiceId == "gmail");
        Assert.Equal("none", gmail.Credential);
    }

    private void Common(IWebHostBuilder host)
    {
        host.UseSetting("GITHUB_TOKEN", DeploymentToken)
            .ConfigureLogging(logging => logging.AddProvider(_logs))
            .ConfigureTestServices(services => services.AddHttpClient(GitHubConnector.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => _gitHub));
    }

    /// <summary>A logged-in user with a GitHub connection: gho_user_token / ghr_refresh, expiring at expiresAt.</summary>
    private async Task<(HttpClient Client, Guid UserId)> SeedAsync(DateTimeOffset expiresAt)
    {
        var (client, userId) = await _host.LoggedInAsync();
        await using var db = _host.NewDb();
        var row = new UserService
        {
            UserId = userId,
            ServiceId = "github",
            ExternalAccount = "octocat",
            ExpiresAt = expiresAt,
            Scopes = "public_repo",
        };
        _host.Protector.SetTokens(row, UserToken, "ghr_refresh");
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
        return (client, userId);
    }

    private async Task<string> TokensAsync(Guid userId)
    {
        await using var scope = _host.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ConnectionTokens>().GetValidAccessTokenAsync(userId, "github");
    }

    private static StoredConnection Connection(OAuthTestHost host, Guid userId) =>
        new(host.Factory.Services.GetRequiredService<IServiceScopeFactory>(), userId, "github");

    private static Task<PollResult> PollAsync(OAuthTestHost host, Guid userId)
    {
        var trigger = host.Factory.Services.GetServices<INodeType>().OfType<ITriggerNode>().Single(n => n.Type == "github.new_issue");
        var parameters = JsonDocument.Parse("""{ "owner": "octo", "repo": "demo" }""").RootElement;
        return trigger.PollAsync(
            new TriggerContext(Guid.NewGuid(), userId, parameters, null, Connection(host, userId)), CancellationToken.None);
    }

    private static Task CommentAsync(OAuthTestHost host, Guid userId)
    {
        var reaction = host.Factory.Services.GetServices<INodeType>().OfType<IReactionNode>().Single(n => n.Type == "github.comment_issue");
        return reaction.ExecuteAsync(
            new ReactionContext(userId, "step-1", JsonDocument.Parse(Repository).RootElement, Connection(host, userId)),
            CancellationToken.None);
    }

    private static async Task<ConnectionStatusResponse> StatusAsync(HttpClient client, string serviceId)
    {
        var listed = await client.GetFromJsonAsync<List<ConnectionStatusResponse>>("/connections");
        return Assert.Single(listed!, s => s.ServiceId == serviceId);
    }

    /// <summary>api.github.com for the two nodes: an empty issue list, a created comment, or the status set.</summary>
    private sealed class FakeGitHubApi : HttpMessageHandler
    {
        public HttpStatusCode? Status { get; set; }

        public ConcurrentQueue<(HttpMethod Method, string? Authorization)> Sent { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Enqueue((request.Method, request.Headers.Authorization?.ToString()));
            var (status, body) = Status is { } forced
                ? (forced, "{}")
                : request.Method == HttpMethod.Get
                    ? (HttpStatusCode.OK, "[]")
                    : (HttpStatusCode.Created, """{ "html_url": "https://github.com/octo/demo/issues/7#issuecomment-1" }""");
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }

    /// <summary>Keeps every log line the hosts write, to check that no token ever reaches one.</summary>
    private sealed class LogRecorder : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IReadOnlyList<string> Messages() => [.. _messages];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _messages.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }
}
