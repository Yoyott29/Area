using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Area.Api.Endpoints;
using Area.Connectors.Gmail;
using Area.Core.Registry;
using Area.Engine;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Area.Api.Tests;

/// <summary>
/// SEC-CRYPTO evidence: a reaction that reads, refreshes and sends a stored access token, run end to end
/// on a real PostgreSQL, leaves no token value in anything the server logged. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class TokenLogTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string StoredAccess = "ya29.StoredAccessTokenThatMustNeverBeLogged";
    private const string StoredRefresh = "1//StoredRefreshTokenThatMustNeverBeLogged";
    private const string FreshAccess = "ya29.FreshAccessTokenThatMustNeverBeLogged";
    private const string FreshRefresh = "1//FreshRefreshTokenThatMustNeverBeLogged";

    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [ { "id": "mail", "type": "gmail.send_email",
                      "params": { "to": "lead@example.com", "subject": "Build", "body": "It passed" } } ],
          "else": []
        }
        """).RootElement;

    [Fact]
    public async Task A_full_reaction_leaves_no_access_token_in_the_logs()
    {
        var run = await RunReactionAsync(_ => GmailAnswer(HttpStatusCode.OK, """{ "id": "sent-1", "threadId": "t-1" }"""));

        Assert.Equal(("succeeded", "succeeded"), (run.Run.Status, Assert.Single(run.Run.Steps, s => s.NodeId == "mail").Status));
        AssertTheTokensWentThroughTheReaction(run);
        AssertNoTokenInTheLogs(run.Logs);
    }

    [Fact]
    public async Task A_reaction_the_provider_refuses_leaves_no_access_token_in_the_logs()
    {
        var run = await RunReactionAsync(_ => GmailAnswer(HttpStatusCode.Unauthorized, """{ "error": { "code": 401, "status": "UNAUTHENTICATED" } }"""));

        Assert.Equal("failed", Assert.Single(run.Run.Steps, s => s.NodeId == "mail").Status);
        AssertTheTokensWentThroughTheReaction(run);
        AssertNoTokenInTheLogs(run.Logs);
    }

    // The test would pass for the wrong reason if the tokens never reached the code that could log them.
    private static void AssertTheTokensWentThroughTheReaction(ReactionRun run)
    {
        Assert.Equal("Bearer " + FreshAccess, Assert.Single(run.GmailRequests));
        Assert.Equal(StoredRefresh, Assert.Single(run.Provider.TokenCalls).Form["refresh_token"]);
    }

    private static void AssertNoTokenInTheLogs(CapturedLogs logs)
    {
        Assert.NotEmpty(logs.Lines);
        var everything = string.Join('\n', logs.Lines);
        Assert.Contains("gmail", everything, StringComparison.OrdinalIgnoreCase);
        foreach (var token in new[] { StoredAccess, StoredRefresh, FreshAccess, FreshRefresh })
        {
            Assert.DoesNotContain(token, everything, StringComparison.Ordinal);
        }
    }

    private async Task<ReactionRun> RunReactionAsync(Func<HttpRequestMessage, HttpResponseMessage> gmailAnswer)
    {
        var logs = new CapturedLogs();
        var gmail = new FakeGmailHandler(gmailAnswer);
        var provider = new FakeOAuthServer
        {
            OnToken = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK, new
            {
                access_token = FreshAccess,
                refresh_token = FreshRefresh,
                expires_in = 3600,
            })),
        };
        using var host = api.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("Area:OAuth:google:ClientId", "client-123")
            .UseSetting("Area:OAuth:google:ClientSecret", "secret-xyz")
            .UseSetting("Area:OAuth:google:RedirectUri", FakeOAuthServer.RedirectUri)
            .UseSetting("Area:OAuth:google:TokenEndpoint", FakeOAuthServer.TokenUrl)
            .ConfigureTestServices(services =>
            {
                // The test drives the one pass itself, so nothing else takes the run.
                foreach (var loop in services.Where(d =>
                             d.ImplementationType == typeof(HookScheduler) || d.ImplementationType == typeof(RunWorker)).ToList())
                {
                    services.Remove(loop);
                }

                services.AddSingleton(provider.Client());
                services.AddHttpClient(GmailConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => gmail);
                services.AddLogging(logging => logging
                    .AddProvider(logs)
                    .AddFilter<CapturedLogs>(null, LogLevel.Trace));
            }));

        var client = await LoggedInAsync(host);
        var userId = (await client.GetFromJsonAsync<UserResponse>("/me"))!.Id;
        await ConnectGmailAsync(host, userId);
        var area = (await (await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Mail me", Workflow)))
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
        return new ReactionRun(Assert.Single(runs), logs, gmail.Authorizations, provider);
    }

    // A Gmail connection whose access token is about to expire, so the reaction refreshes it before sending.
    private static async Task ConnectGmailAsync(WebApplicationFactory<Program> host, Guid userId)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var row = new UserService
        {
            UserId = userId,
            ServiceId = "gmail",
            ExternalAccount = "octo@example.com",
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(10),
            Scopes = "openid email",
        };
        scope.ServiceProvider.GetRequiredService<TokenProtector>().SetTokens(row, StoredAccess, StoredRefresh);
        db.UserServices.Add(row);
        await db.SaveChangesAsync();
    }

    private static async Task<HttpClient> LoggedInAsync(WebApplicationFactory<Program> host)
    {
        var email = ApiDatabaseFixture.NewEmail();
        var client = host.CreateClient();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    private static HttpResponseMessage GmailAnswer(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed record ReactionRun(
        RunResponse Run, CapturedLogs Logs, IReadOnlyList<string?> GmailRequests, FakeOAuthServer Provider);

    /// <summary>Stands in for gmail.googleapis.com and keeps the Authorization header of each call.</summary>
    private sealed class FakeGmailHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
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
            return Task.FromResult(respond(request));
        }
    }

    /// <summary>Everything the host logged, at every level and category: message, structured values,
    /// exception and scopes.</summary>
    private sealed class CapturedLogs : ILoggerProvider, ISupportExternalScope
    {
        private readonly List<string> _lines = [];
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return _lines.ToArray();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose()
        {
        }

        private sealed class Capture(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => owner._scopes.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var line = new StringBuilder($"{category}: {formatter(state, exception)}");
                if (state is IEnumerable<KeyValuePair<string, object?>> values)
                {
                    line.AppendJoin(' ', values.Select(v => $"{v.Key}={v.Value}"));
                }
                owner._scopes.ForEachScope((scope, text) => text.Append(' ').Append(scope), line);
                line.Append(' ').Append(exception);
                lock (owner._lines)
                {
                    owner._lines.Add(line.ToString());
                }
            }
        }
    }
}
