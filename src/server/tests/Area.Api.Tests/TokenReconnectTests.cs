using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Area.Api.Endpoints;
using Area.Connectors.GitHub;
using Area.Core.Registry;
using Area.Engine;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Area.Api.Tests;

/// <summary>
/// A stored token that no longer opens -- its key version names a key that is gone, or the blob was edited --
/// seen by a real run on a real PostgreSQL. The reaction that reads it stops as a reconnection and the row is
/// flagged, so the Services page asks for what the step already said. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TokenReconnectTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string Service = "github";
    private const string DeploymentToken = "ghp_deployment_token";
    private const string StoredAccess = "stored-access-value";
    private const string StoredRefresh = "stored-refresh-value";
    private const string FreshValue = "fresh-token-value";

    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [ { "id": "say", "type": "github.comment_issue",
                      "params": { "owner": "octo", "repo": "demo", "issue_number": 7, "body": "It passed" } } ],
          "else": []
        }
        """).RootElement;

    [Fact]
    public async Task An_unreadable_access_token_stops_the_reaction_as_a_reconnection()
    {
        var run = await RunAsync(editAccess: true, expiresAt: null);

        // Not unexpected_error, and not four attempts spent on it: the fix is known, so the run stops at once.
        Assert.Equal(("failed", "reconnect_required"), (run.Run.Status, run.Run.ErrorCode));
        var step = Assert.Single(run.Run.Steps, s => s.NodeId == "say");
        Assert.Equal(("failed", "reconnect_required", 1), (step.Status, step.ErrorCode, step.Attempts));
        Assert.Contains(Service, step.ErrorMessage!, StringComparison.Ordinal);
        Assert.Contains("cannot be read", step.ErrorMessage!, StringComparison.Ordinal);
        Assert.Contains("Services page", step.ErrorMessage!, StringComparison.Ordinal);
        // Neither GitHub nor the deployment token takes over for a grant that cannot be read.
        Assert.Empty(run.GitHubRequests);

        // The row says what to do, and keeps what it holds so the account can still be named.
        Assert.Equal("needs_reconnect", run.Row.Status);
        Assert.Equal(("needs_reconnect", "none"), (run.Shown.Status, run.Shown.Credential));
        Assert.True(run.AccessBlobKept);
        Assert.Equal(StoredRefresh, run.RefreshOpensAs);
    }

    [Fact]
    public async Task An_unreadable_refresh_token_asks_for_a_reconnection_before_calling_the_provider()
    {
        var run = await RunAsync(editAccess: false, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));

        Assert.Equal(("failed", "reconnect_required"), (run.Run.Status, run.Run.ErrorCode));
        var step = Assert.Single(run.Run.Steps, s => s.NodeId == "say");
        Assert.Equal(("failed", "reconnect_required", 1), (step.Status, step.ErrorCode, step.Attempts));
        // The row expired, so the loss is found in the refresh blob, and the provider is never asked.
        Assert.StartsWith("The refresh token of service", step.ErrorMessage!, StringComparison.Ordinal);
        Assert.Empty(run.ProviderTokenCalls);
        Assert.Empty(run.GitHubRequests);
        Assert.Equal("needs_reconnect", run.Row.Status);
    }

    /// <summary>One user, one GitHub connection whose blob has been edited, one manual run taken by the worker.</summary>
    private async Task<Attempt> RunAsync(bool editAccess, DateTimeOffset? expiresAt)
    {
        var gitHub = new FakeGitHubApi();
        var provider = new FakeOAuthServer
        {
            OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK, new
            {
                access_token = FreshValue,
                refresh_token = FreshValue,
                expires_in = 3600,
            })),
        };
        using var host = api.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("GITHUB_TOKEN", DeploymentToken)
            .UseSetting("Area:OAuth:github:ClientId", "github-client")
            .UseSetting("Area:OAuth:github:ClientSecret", "github-secret")
            .UseSetting("Area:OAuth:github:RedirectUri", FakeOAuthServer.RedirectUri)
            .UseSetting("Area:OAuth:github:TokenEndpoint", FakeOAuthServer.TokenUrl)
            .UseSetting("Area:OAuth:github:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl)
            .ConfigureTestServices(services =>
            {
                // The test drives the one pass itself, so nothing else takes the run.
                foreach (var loop in services.Where(d =>
                             d.ImplementationType == typeof(HookScheduler) || d.ImplementationType == typeof(RunWorker)).ToList())
                {
                    services.Remove(loop);
                }

                services.AddSingleton(provider.Client());
                services.AddHttpClient(GitHubConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => gitHub);
            }));

        var (client, userId) = await LoggedInAsync(host);
        var written = await ConnectGitHubAsync(host, userId, editAccess, expiresAt);
        var area = (await (await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Comment it", Workflow)))
            .Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync($"/areas/{area.Id}/runs", null)).StatusCode);

        var worker = new RunWorker(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            host.Services.GetRequiredService<INodeRegistry>(),
            TimeProvider.System,
            Options.Create(new EngineOptions()),
            host.Services.GetRequiredService<ILogger<RunWorker>>());
        Assert.True(await worker.PassAsync(CancellationToken.None));

        var runs = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!;
        var shown = await StatusAsync(client);
        return await Attempt.AfterAsync(Assert.Single(runs), shown, host, userId, written, gitHub, provider);
    }

    /// <summary>A GitHub connection holding the stored pair, with one byte of the chosen blob flipped after it
    /// was encrypted: the shape of a blob a dropped key or an edit leaves behind.</summary>
    private static async Task<byte[]> ConnectGitHubAsync(
        WebApplicationFactory<Program> host, Guid userId, bool editAccess, DateTimeOffset? expiresAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var row = new UserService
        {
            UserId = userId,
            ServiceId = Service,
            ExternalAccount = "octocat",
            ExpiresAt = expiresAt,
            Scopes = "public_repo",
        };
        scope.ServiceProvider.GetRequiredService<TokenProtector>().SetTokens(row, StoredAccess, StoredRefresh);
        (editAccess ? row.AccessTokenEnc : row.RefreshTokenEnc!)[^1] ^= 0x01;
        var written = row.AccessTokenEnc.ToArray();
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
        return written;
    }

    private static async Task<(HttpClient Client, Guid UserId)> LoggedInAsync(WebApplicationFactory<Program> host)
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = host.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return (client, (await client.GetFromJsonAsync<UserResponse>("/me"))!.Id);
    }

    /// <summary>The run, the connection row it left behind, and what the outside world saw.</summary>
    private sealed record Attempt(
        RunResponse Run,
        ConnectionStatusResponse Shown,
        UserService Row,
        byte[] WrittenAccess,
        string? RefreshOpensAs,
        IReadOnlyList<string?> GitHubRequests,
        IReadOnlyList<FakeCall> ProviderTokenCalls)
    {
        public static async Task<Attempt> AfterAsync(
            RunResponse run,
            ConnectionStatusResponse shown,
            WebApplicationFactory<Program> host,
            Guid userId,
            byte[] written,
            FakeGitHubApi gitHub,
            FakeOAuthServer provider)
        {
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            var row = await db.UserServices.AsNoTracking().SingleAsync(s => s.UserId == userId && s.ServiceId == Service);
            var protector = scope.ServiceProvider.GetRequiredService<TokenProtector>();
            string? refresh;
            try
            {
                refresh = protector.ReadRefreshToken(row);
            }
            catch (TokenUnreadableException)
            {
                refresh = null;
            }
            return new Attempt(run, shown, row, written, refresh, gitHub.Authorizations, provider.TokenCalls);
        }

        /// <summary>The unreadable blob is still in the row, byte for byte: only the status moved.</summary>
        public bool AccessBlobKept => Row.AccessTokenEnc.SequenceEqual(WrittenAccess);
    }

    /// <summary>The service as the Services page lists it, read while the host is still up.</summary>
    private static async Task<ConnectionStatusResponse> StatusAsync(HttpClient client)
    {
        var listed = await client.GetFromJsonAsync<List<ConnectionStatusResponse>>("/connections");
        return Assert.Single(listed!, s => s.ServiceId == Service);
    }

    /// <summary>Stands in for api.github.com and keeps the Authorization header of each call.</summary>
    private sealed class FakeGitHubApi : HttpMessageHandler
    {
        private readonly List<string?> _authorizations = [];

        public IReadOnlyList<string?> Authorizations
        {
            get
            {
                lock (_authorizations)
                {
                    return _authorizations.ToArray();
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (_authorizations)
            {
                _authorizations.Add(request.Headers.Authorization?.ToString());
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent(
                    """{ "html_url": "https://github.com/octo/demo/issues/7#issuecomment-1" }""",
                    Encoding.UTF8, "application/json"),
            });
        }
    }
}
