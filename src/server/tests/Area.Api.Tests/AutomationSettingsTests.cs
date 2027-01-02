using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Endpoints;
using Area.Connectors.Gmail;
using Area.Core.Registry;
using Area.Engine;
using Area.Engine.Runs;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Area.Api.Tests;

/// <summary>The settings saved with an automation, and its incoming webhook. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class AutomationSettingsTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    [Fact]
    public async Task The_settings_sent_on_creation_are_read_back()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var client = await RunHistoryTests.LoggedInAsync(host);

        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Careful", RunHistoryTests.NotifyingWorkflow, 2, true));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{created.Id}"))!;
        Assert.Equal((2, true), (created.RetryMaxAttempts, created.NotifyOnFailure));
        Assert.Equal((2, true), (read.RetryMaxAttempts, read.NotifyOnFailure));
    }

    [Fact]
    public async Task Patch_changes_the_settings_it_names_and_keeps_the_others()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var client = await RunHistoryTests.LoggedInAsync(host);
        var area = await RunHistoryTests.CreateAreaAsync(client);
        Assert.Equal((null, false), (area.RetryMaxAttempts, area.NotifyOnFailure));

        var retried = await PatchAsync(client, area.Id, new { retryMaxAttempts = 3, notifyOnFailure = true });
        Assert.Equal((3, true), (retried.RetryMaxAttempts, retried.NotifyOnFailure));

        var renamed = await PatchAsync(client, area.Id, new { name = "Renamed" });
        Assert.Equal((3, true), (renamed.RetryMaxAttempts, renamed.NotifyOnFailure));

        var silent = await PatchAsync(client, area.Id, new { notifyOnFailure = false });
        Assert.Equal((3, false), (silent.RetryMaxAttempts, silent.NotifyOnFailure));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task A_number_of_attempts_out_of_range_gets_400_and_changes_nothing(int attempts)
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var client = await RunHistoryTests.LoggedInAsync(host);
        var area = await RunHistoryTests.CreateAreaAsync(client);

        var create = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Too many", RunHistoryTests.NotifyingWorkflow, attempts));
        var patch = await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(Name: "Changed", RetryMaxAttempts: attempts));

        foreach (var response in new[] { create, patch })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
            var codes = ((JsonElement)problem.Extensions["codes"]!).Deserialize<Dictionary<string, string[]>>()!;
            Assert.Equal(["out_of_range"], codes["retryMaxAttempts"]);
        }
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.Equal((area.Name, null), (read.Name, read.RetryMaxAttempts));
    }

    [Fact]
    public async Task The_address_the_page_shows_starts_the_automation_without_a_token()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var owner = await RunHistoryTests.LoggedInAsync(host);
        var area = await RunHistoryTests.CreateAreaAsync(owner);
        var read = (await owner.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.Equal($"http://localhost/hooks/{area.Id}", read.HookUrl);
        Assert.Equal(read.HookUrl, area.HookUrl);

        // What a calling service sends: a body of its own, in a format this API does not read.
        var response = await host.CreateClient().PostAsync(read.HookUrl, new StringContent("ping=1", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var queued = (await response.Content.ReadFromJsonAsync<RunQueuedResponse>())!;
        var run = Assert.Single((await owner.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!);
        Assert.Equal((queued.Id, "queued"), (run.Id, run.Status));
        Assert.StartsWith("webhook:", run.EventKey);
    }

    [Fact]
    public async Task The_address_uses_the_public_url_of_the_api_when_one_is_configured()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory)
            .WithWebHostBuilder(builder => builder.UseSetting(AuthEndpoints.ApiPublicUrlKey, "https://api.area.example/"));
        var client = await RunHistoryTests.LoggedInAsync(host);

        var area = await RunHistoryTests.CreateAreaAsync(client);

        Assert.Equal($"https://api.area.example/hooks/{area.Id}", area.HookUrl);
    }

    [Fact]
    public async Task A_webhook_on_a_paused_automation_gets_409_and_queues_nothing()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var owner = await RunHistoryTests.LoggedInAsync(host);
        var area = await RunHistoryTests.CreateAreaAsync(owner);
        await PatchAsync(owner, area.Id, new { enabled = false });

        var refused = await host.CreateClient().PostAsync($"/hooks/{area.Id}", null);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = (await refused.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Equal(HookEndpoints.AreaPaused, ((JsonElement)problem.Extensions["code"]!).GetString());
        Assert.Empty((await owner.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!);

        // Switched on again, the same address works.
        await PatchAsync(owner, area.Id, new { enabled = true });
        Assert.Equal(HttpStatusCode.Accepted, (await host.CreateClient().PostAsync($"/hooks/{area.Id}", null)).StatusCode);
    }

    [Fact]
    public async Task A_webhook_on_an_unknown_automation_gets_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client().PostAsync($"/hooks/{Guid.NewGuid()}", null)).StatusCode);
    }

    private static async Task<AreaResponse> PatchAsync(HttpClient client, Guid id, object body)
    {
        var response = await client.PatchAsync($"/areas/{id}", JsonContent.Create(body));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
    }
}

/// <summary>
/// The retry setting and the failure mail, run by the real worker against a fake Gmail. Every test ends with no
/// run left due, because the worker takes any due run of the shared database. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class FailureNoticeTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string OwnerToken = "ya29.owner";

    [Fact]
    public async Task A_run_that_fails_twice_then_works_ends_succeeded_and_sends_no_mail()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 3, notifyOnFailure: true, connected: true);
        scene.Reaction.FailuresLeft = 2;

        var run = await scene.RunToTheEndAsync();

        Assert.Equal(("succeeded", (string?)null), (run.Status, run.ErrorCode));
        var notify = Assert.Single(run.Steps, s => s.NodeId == "notify");
        Assert.Equal(("succeeded", 3), (notify.Status, notify.Attempts));
        Assert.Equal(3, scene.Reaction.Calls);
        Assert.Empty(scene.Gmail.Mails);
    }

    [Fact]
    public async Task A_run_that_fails_after_three_retries_sends_one_mail_from_the_owners_account()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 4, notifyOnFailure: true, connected: true);
        scene.Reaction.FailuresLeft = int.MaxValue;

        var run = await scene.RunToTheEndAsync();

        Assert.Equal(("dead_letter", 4), (run.Status, scene.Reaction.Calls));
        var (authorization, mail) = Assert.Single(scene.Gmail.Mails);
        Assert.Equal("Bearer " + OwnerToken, authorization);
        Assert.Contains($"To: {scene.Email}\r\n", mail);
        Assert.Contains("transient_error", mail);
        Assert.Contains(run.Id.ToString(), mail);
    }

    [Fact]
    public async Task A_poll_that_never_answers_sends_one_mail_after_its_last_attempt()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 2, notifyOnFailure: true, connected: true);
        scene.Trigger.Broken = true;

        var run = await scene.RunToTheEndAsync();

        Assert.Equal(("dead_letter", 2), (run.Status, Assert.Single(run.Steps).Attempts));
        Assert.Single(scene.Gmail.Mails);
    }

    [Fact]
    public async Task A_run_replayed_and_failing_again_sends_no_second_mail()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 1, notifyOnFailure: true, connected: true);
        scene.Reaction.FailuresLeft = int.MaxValue;
        var run = await scene.RunToTheEndAsync();

        (await scene.Client.PostAsync($"/areas/{scene.AreaId}/runs/{run.Id}/replay", null)).EnsureSuccessStatusCode();
        var replayed = await scene.DrainAsync(run.Id);

        Assert.Equal(("dead_letter", 2), (replayed.Status, scene.Reaction.Calls));
        Assert.Single(scene.Gmail.Mails);
    }

    // The server's own Gmail token is set, so a mail could leave: it must not, it is not the owner's account.
    [Fact]
    public async Task Without_a_mail_connection_the_run_fails_as_usual_and_no_mail_leaves()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 1, notifyOnFailure: true, connected: false);
        scene.Reaction.FailuresLeft = int.MaxValue;

        var run = await scene.RunToTheEndAsync();

        Assert.Equal(("dead_letter", "transient_error"), (run.Status, run.ErrorCode));
        Assert.Empty(scene.Gmail.Mails);
        Assert.Null(await scene.FailureNotifiedAtAsync(run.Id));
    }

    [Fact]
    public async Task An_automation_that_did_not_ask_for_the_warning_sends_none()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 1, notifyOnFailure: false, connected: true);
        scene.Reaction.FailuresLeft = int.MaxValue;

        Assert.Equal("dead_letter", (await scene.RunToTheEndAsync()).Status);
        Assert.Empty(scene.Gmail.Mails);
    }

    [Fact]
    public async Task A_mail_gmail_refuses_leaves_the_run_as_it_ended()
    {
        await using var scene = await SceneAsync(retryMaxAttempts: 1, notifyOnFailure: true, connected: true);
        scene.Reaction.FailuresLeft = int.MaxValue;
        scene.Gmail.Status = HttpStatusCode.Forbidden;

        var run = await scene.RunToTheEndAsync();

        Assert.Equal(("dead_letter", "transient_error"), (run.Status, run.ErrorCode));
        Assert.Single(scene.Gmail.Mails);
    }

    private async Task<Scene> SceneAsync(int retryMaxAttempts, bool notifyOnFailure, bool connected)
    {
        var gmail = new FakeGmailInbox();
        var host = RunHistoryTests.WithoutEngine(api.Factory).WithWebHostBuilder(builder => builder
            .UseSetting("GMAIL_ACCESS_TOKEN", "ya29.server")
            .ConfigureTestServices(services =>
                services.AddHttpClient(GmailConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => gmail)));
        var client = await RunHistoryTests.LoggedInAsync(host);
        var me = (await client.GetFromJsonAsync<UserResponse>("/me"))!;
        if (connected)
        {
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            var row = new UserService { UserId = me.Id, ServiceId = "gmail", ExternalAccount = "owner@example.com" };
            scope.ServiceProvider.GetRequiredService<TokenProtector>().SetTokens(row, OwnerToken, null);
            db.UserServices.Add(row);
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync("/areas",
            new CreateAreaRequest("Notifier", RunHistoryTests.NotifyingWorkflow, retryMaxAttempts, notifyOnFailure));
        response.EnsureSuccessStatusCode();
        var area = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        return new Scene(host, client, area.Id, me.Email, gmail);
    }

    /// <summary>One automation, its fake nodes and the worker that runs it.</summary>
    private sealed class Scene : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _host;
        private readonly TestClock _clock = new(DateTimeOffset.UtcNow.AddMinutes(1));
        private readonly RunWorker _worker;

        public Scene(WebApplicationFactory<Program> host, HttpClient client, Guid areaId, string email, FakeGmailInbox gmail)
        {
            (_host, Client, AreaId, Email, Gmail) = (host, client, areaId, email, gmail);
            _worker = new RunWorker(
                host.Services.GetRequiredService<IServiceScopeFactory>(),
                new FakeNodes(Trigger, Reaction),
                _clock,
                host.Services.GetRequiredService<IOptions<EngineOptions>>(),
                NullLogger<RunWorker>.Instance);
        }

        public HttpClient Client { get; }

        public Guid AreaId { get; }

        public string Email { get; }

        public FakeGmailInbox Gmail { get; }

        public FlakyTrigger Trigger { get; } = new();

        public FlakyReaction Reaction { get; } = new();

        public async Task<RunResponse> RunToTheEndAsync()
        {
            var response = await Client.PostAsync($"/areas/{AreaId}/runs", null);
            response.EnsureSuccessStatusCode();
            return await DrainAsync((await response.Content.ReadFromJsonAsync<RunQueuedResponse>())!.Id);
        }

        // One pass per attempt; the longest wait between two attempts here is under two minutes.
        public async Task<RunResponse> DrainAsync(Guid runId)
        {
            for (var pass = 0; await _worker.PassAsync(CancellationToken.None); pass++)
            {
                Assert.True(pass < 10, "The run never ended.");
                _clock.Advance(TimeSpan.FromMinutes(2));
            }
            return (await Client.GetFromJsonAsync<RunResponse>($"/areas/{AreaId}/runs/{runId}"))!;
        }

        public async Task<DateTimeOffset?> FailureNotifiedAtAsync(Guid runId)
        {
            using var scope = _host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            return await db.Runs.Where(r => r.Id == runId).Select(r => r.FailureNotifiedAt).SingleAsync();
        }

        public ValueTask DisposeAsync() => _host.DisposeAsync();
    }

    /// <summary>Stands in for gmail.googleapis.com and keeps every mail it was asked to send, decoded.</summary>
    private sealed class FakeGmailInbox : HttpMessageHandler
    {
        public List<(string? Authorization, string Mail)> Mails { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.EndsWith("/messages/send", request.RequestUri!.AbsolutePath);
            var raw = (string)JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!["raw"]!;
            var base64 = raw.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            Mails.Add((request.Headers.Authorization?.ToString(), Encoding.UTF8.GetString(Convert.FromBase64String(base64))));
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent("""{ "id": "sent-1", "threadId": "t-1" }""", Encoding.UTF8, "application/json"),
            };
        }
    }

    // Stands in for timer.every_x_minutes: one event, or a service that never answers.
    private sealed class FlakyTrigger : ITriggerNode
    {
        public bool Broken { get; set; }

        public string Type => "timer.every_x_minutes";

        public string ServiceId => "timer";

        public NodeKind Kind => NodeKind.Trigger;

        public string Description => "A trigger the test breaks.";

        public Type ParametersType => typeof(JsonElement);

        public Type OutputType => typeof(JsonElement);

        public TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct) => Broken
            ? throw new TransientNodeException("The service answered 503.")
            : Task.FromResult(new PollResult([new TriggerEvent("tick-1", new { fired_at = "2026-12-07T10:00:00Z" })], null));
    }

    // Stands in for ntfy.send_notification: fails as many times as the test says, then works.
    private sealed class FlakyReaction : IReactionNode
    {
        public int FailuresLeft { get; set; }

        public int Calls { get; private set; }

        public string Type => "ntfy.send_notification";

        public string ServiceId => "ntfy";

        public NodeKind Kind => NodeKind.Reaction;

        public string Description => "A reaction the test breaks.";

        public Type ParametersType => typeof(JsonElement);

        public Type OutputType => typeof(JsonElement);

        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
        {
            Calls++;
            return FailuresLeft-- > 0
                ? throw new TransientNodeException("The service answered 503.")
                : Task.FromResult(new JsonObject { ["message_id"] = "m-1" });
        }
    }

    private sealed class FakeNodes(params INodeType[] nodes) : INodeRegistry
    {
        public IReadOnlyList<ServiceInfo> Services => [];

        public IReadOnlyList<INodeType> Nodes => nodes;

        public INodeType? Find(string type) => nodes.FirstOrDefault(node => node.Type == type);

        public IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind) =>
            nodes.Where(node => node.ServiceId == serviceId && node.Kind == kind);
    }
}
