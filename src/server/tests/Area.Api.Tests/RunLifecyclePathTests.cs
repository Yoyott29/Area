using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Endpoints;
using Area.Core.Registry;
using Area.Engine;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Area.Api.Tests;

/// <summary>
/// Runs created and read through the API, executed by the real scheduler and worker with stand-in nodes.
/// Each test has a database of its own, since both take whatever is due. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RunLifecyclePathTests : IAsyncLifetime
{
    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [
            { "id": "first", "type": "ntfy.send_notification", "params": { "topic": "area-tests", "message": "one" } },
            { "id": "second", "type": "ntfy.send_notification", "params": { "topic": "area-tests", "message": "two" } }
          ]
        }
        """).RootElement;

    private readonly ApiDatabaseFixture _api = new();
    private readonly TestClock _clock = new(DateTimeOffset.UtcNow.AddMinutes(1));
    private readonly Reaction _reaction = new();
    private WebApplicationFactory<Program> _host = null!;

    public async Task InitializeAsync()
    {
        await _api.InitializeAsync();
        _host = RunHistoryTests.WithoutEngine(_api.Factory);
    }

    public async Task DisposeAsync()
    {
        await _host.DisposeAsync();
        await _api.DisposeAsync();
    }

    [Fact]
    public async Task A_scheduled_tick_is_delivered_and_shows_as_succeeded_in_the_history()
    {
        var (client, area) = await AreaAsync();
        var scheduler = new HookScheduler(
            Scopes, _clock, _host.Services.GetRequiredService<IOptions<EngineOptions>>(), NullLogger<HookScheduler>.Instance);

        Assert.Equal(1, (await scheduler.PassAsync(CancellationToken.None)).Enqueued);
        Assert.True(await Worker().PassAsync(CancellationToken.None));

        var run = Assert.Single((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area}/runs"))!);
        Assert.Equal("succeeded", run.Status);
        Assert.StartsWith("poll:", run.EventKey);
        Assert.Equal(["first", "second", "trigger"], run.Steps.Select(s => s.NodeId).Order());
        Assert.Equal([$"{run.Id}:first", $"{run.Id}:second"], _reaction.Keys);
    }

    [Fact]
    public async Task A_reaction_that_fails_once_waits_then_succeeds_without_repeating_the_others()
    {
        var (client, area) = await AreaAsync();
        _reaction.Failure = new TransientNodeException("The service answered 503.");
        var id = await TriggerAsync(client, area);

        await Worker().PassAsync(CancellationToken.None);

        var waiting = await RunAsync(client, area, id);
        Assert.Equal(("waiting_retry", "transient_error"), (waiting.Status, waiting.ErrorCode));
        Assert.NotNull(waiting.NextAttemptAt);
        Assert.Null(waiting.FinishedAt);

        _reaction.Failure = null;
        _clock.Advance(TimeSpan.FromHours(1));
        await Worker().PassAsync(CancellationToken.None);

        var done = await RunAsync(client, area, id);
        Assert.Equal(("succeeded", (string?)null), (done.Status, done.ErrorCode));
        Assert.Equal(2, done.Steps.Single(s => s.NodeId == "second").Attempts);
        Assert.Equal([$"{id}:first", $"{id}:second", $"{id}:second"], _reaction.Keys);
    }

    [Fact]
    public async Task A_reaction_that_spends_every_attempt_is_dead_lettered_and_replayed_from_that_step()
    {
        var (client, area) = await AreaAsync();
        _reaction.Failure = new TransientNodeException("The service answered 503.");
        var id = await TriggerAsync(client, area);
        var attempts = _host.Services.GetRequiredService<IOptions<EngineOptions>>().Value.Retry.MaxAttempts;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            Assert.True(await Worker().PassAsync(CancellationToken.None));
            _clock.Advance(TimeSpan.FromHours(1));
        }

        var dead = Assert.Single((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area}/dead-letters"))!);
        Assert.Equal((id, "dead_letter"), (dead.Id, dead.Status));
        Assert.Equal(attempts, dead.Steps.Single(s => s.NodeId == "second").Attempts);

        _reaction.Failure = null;
        await ReplayAsync(client, area, id);
        await Worker().PassAsync(CancellationToken.None);

        Assert.Equal("succeeded", (await RunAsync(client, area, id)).Status);
        Assert.Single(_reaction.Keys, $"{id}:first");
    }

    [Fact]
    public async Task A_permanent_reaction_failure_ends_failed_and_can_be_replayed_once_fixed()
    {
        var (client, area) = await AreaAsync();
        _reaction.Failure = new PermanentNodeException("no_access", "The token was revoked.");
        var id = await TriggerAsync(client, area);

        await Worker().PassAsync(CancellationToken.None);

        var failed = await RunAsync(client, area, id);
        Assert.Equal(("failed", "no_access"), (failed.Status, failed.ErrorCode));
        Assert.Empty((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area}/dead-letters"))!);

        _reaction.Failure = null;
        await ReplayAsync(client, area, id);
        await Worker().PassAsync(CancellationToken.None);

        Assert.Equal("succeeded", (await RunAsync(client, area, id)).Status);
        Assert.Single(_reaction.Keys, $"{id}:first");
    }

    [Fact]
    public async Task A_run_whose_worker_died_is_resumed_after_the_lease_with_the_same_keys()
    {
        var (client, area) = await AreaAsync();
        using var death = new CancellationTokenSource();
        _reaction.Dies = death;
        var id = await TriggerAsync(client, area);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Worker().PassAsync(death.Token));
        _reaction.Dies = null;

        Assert.Equal("running", (await RunAsync(client, area, id)).Status);
        Assert.False(await Worker().PassAsync(CancellationToken.None));
        _clock.Advance(RunQueue.RunningLease + TimeSpan.FromSeconds(1));
        Assert.True(await Worker().PassAsync(CancellationToken.None));

        Assert.Equal("succeeded", (await RunAsync(client, area, id)).Status);
        Assert.Equal([$"{id}:first", $"{id}:second", $"{id}:second"], _reaction.Keys);
    }

    private IServiceScopeFactory Scopes => _host.Services.GetRequiredService<IServiceScopeFactory>();

    private RunWorker Worker() => new(
        Scopes,
        new Registry(new Trigger(), _reaction),
        _clock,
        _host.Services.GetRequiredService<IOptions<EngineOptions>>(),
        NullLogger<RunWorker>.Instance);

    private async Task<(HttpClient Client, Guid AreaId)> AreaAsync()
    {
        var client = await RunHistoryTests.LoggedInAsync(_host);
        var area = await RunHistoryTests.CreateAreaAsync(client, Workflow);
        return (client, area.Id);
    }

    private static async Task<Guid> TriggerAsync(HttpClient client, Guid area)
    {
        var response = await client.PostAsync($"/areas/{area}/runs", null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RunQueuedResponse>())!.Id;
    }

    private static async Task ReplayAsync(HttpClient client, Guid area, Guid run) =>
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync($"/areas/{area}/runs/{run}/replay", null)).StatusCode);

    private static async Task<RunResponse> RunAsync(HttpClient client, Guid area, Guid run) =>
        (await client.GetFromJsonAsync<RunResponse>($"/areas/{area}/runs/{run}"))!;

    private sealed class Trigger : ITriggerNode
    {
        public string Type => "timer.every_x_minutes";
        public string ServiceId => "timer";
        public NodeKind Kind => NodeKind.Trigger;
        public string Description => "Reports one event.";
        public Type ParametersType => typeof(JsonElement);
        public Type OutputType => typeof(JsonElement);
        public TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);
        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct) =>
            Task.FromResult(new PollResult([new TriggerEvent("tick-1", new { fired_at = "2027-01-01T10:00:00Z" })], null));
    }

    /// <summary>The first step always works; Failure and Dies apply to the second.</summary>
    private sealed class Reaction : IReactionNode
    {
        public List<string> Keys { get; } = [];
        public Exception? Failure { get; set; }
        public CancellationTokenSource? Dies { get; set; }

        public string Type => "ntfy.send_notification";
        public string ServiceId => "ntfy";
        public NodeKind Kind => NodeKind.Reaction;
        public string Description => "Records its idempotency keys.";
        public Type ParametersType => typeof(JsonElement);
        public Type OutputType => typeof(JsonElement);
        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
        {
            Keys.Add(ctx.IdempotencyKey);
            if (ctx.IdempotencyKey.EndsWith(":second", StringComparison.Ordinal))
            {
                if (Dies is { } death)
                {
                    death.Cancel();
                    throw new OperationCanceledException(death.Token);
                }
                if (Failure is not null)
                {
                    throw Failure;
                }
            }
            return Task.FromResult(new JsonObject { ["message_id"] = "m-1" });
        }
    }

    private sealed class Registry(params INodeType[] nodes) : INodeRegistry
    {
        public IReadOnlyList<ServiceInfo> Services => [];
        public IReadOnlyList<INodeType> Nodes => nodes;
        public INodeType? Find(string type) => nodes.FirstOrDefault(node => node.Type == type);

        public IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind) =>
            nodes.Where(node => node.ServiceId == serviceId && node.Kind == kind);
    }
}
