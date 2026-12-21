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

/// <summary>
/// The run history of an automation, the manual run and the replay of a dead letter, against a real
/// database. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RunHistoryTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    internal static readonly JsonElement NotifyingWorkflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [ { "id": "notify", "type": "ntfy.send_notification",
                       "params": { "topic": "area-replay", "message": "tick" } } ]
        }
        """).RootElement;

    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [],
          "else": [ { "id": "never", "type": "ntfy.send_notification", "params": { "topic": "area-tests", "message": "never sent" } } ]
        }
        """).RootElement;

    private WebApplicationFactory<Program> Host => WithoutEngine(api.Factory);

    // The worker and the scheduler would take the runs these tests look at, so they stay off.
    internal static WebApplicationFactory<Program> WithoutEngine(WebApplicationFactory<Program> factory) =>
        factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services =>
            {
                foreach (var loop in services.Where(d =>
                             d.ImplementationType == typeof(HookScheduler) || d.ImplementationType == typeof(RunWorker)).ToList())
                {
                    services.Remove(loop);
                }
            }));

    [Fact]
    public async Task Without_a_token_every_run_route_answers_401()
    {
        var client = Host.CreateClient();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/areas/{id}/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/areas/{id}/runs", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/areas/{id}/dead-letters")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/areas/{id}/runs/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/areas/{id}/runs/{id}/replay", null)).StatusCode);
    }

    [Fact]
    public async Task Another_users_automation_gets_404_on_both_run_routes_and_nothing_is_queued()
    {
        using var host = Host;
        var owner = await LoggedInAsync(host);
        var area = await CreateAreaAsync(owner);
        var other = await LoggedInAsync(host);

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/areas/{area.Id}/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/areas/{area.Id}/runs", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/areas/{Guid.NewGuid()}/runs")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/areas/{Guid.NewGuid()}/runs", null)).StatusCode);

        Assert.Empty((await owner.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!);
    }

    [Fact]
    public async Task An_automation_without_runs_lists_an_empty_array()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);

        var response = await client.GetAsync($"/areas/{area.Id}/runs");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_manual_run_is_accepted_queued_and_listed_with_the_runs_that_came_before()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        var earlier = await SeedFinishedRunAsync(host, area.Id, Start);

        var response = await client.PostAsync($"/areas/{area.Id}/runs", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var queued = (await response.Content.ReadFromJsonAsync<RunQueuedResponse>())!;
        Assert.Equal("queued", queued.Status);

        // Only queued: the worker is off here, and nothing ran inside the request.
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            var row = await db.Runs.SingleAsync(r => r.Id == queued.Id);
            Assert.Equal(area.Id, row.AreaId);
            Assert.Equal("queued", row.Status);
            Assert.NotNull(row.NextAttemptAt);
            Assert.Null(row.FinishedAt);
            Assert.True(JsonElement.DeepEquals(Workflow, row.DefinitionSnapshot));
            Assert.Equal(0, await db.RunSteps.CountAsync(s => s.RunId == queued.Id));
        }

        var runs = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!;
        Assert.Equal([queued.Id, earlier], runs.Select(r => r.Id));
        Assert.Equal("queued", runs[0].Status);
        Assert.StartsWith("manual:", runs[0].EventKey);
        Assert.Empty(runs[0].Steps);

        Assert.Equal("succeeded", runs[1].Status);
        Assert.Equal("poll:test", runs[1].EventKey);
        Assert.Equal(Start, runs[1].CreatedAt);
        Assert.Equal(Start.AddSeconds(5), runs[1].FinishedAt);
        Assert.Collection(runs[1].Steps,
            first =>
            {
                Assert.Equal(("has_time", "core.condition", "succeeded", 1), (first.NodeId, first.NodeType, first.Status, first.Attempts));
                Assert.Null(first.ErrorCode);
                Assert.Null(first.ErrorMessage);
            },
            second =>
            {
                Assert.Equal(("alert", "discord.send_message", "failed", 3), (second.NodeId, second.NodeType, second.Status, second.Attempts));
                Assert.Equal("http_500", second.ErrorCode);
                Assert.Equal("The channel is gone.", second.ErrorMessage);
            });
    }

    [Fact]
    public async Task The_run_list_uses_the_camel_case_names_of_the_other_routes_and_leaves_the_payloads_out()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        await SeedFinishedRunAsync(host, area.Id, Start);

        var body = JsonNode.Parse(await client.GetStringAsync($"/areas/{area.Id}/runs"))!.AsArray();

        var run = body.Single()!.AsObject();
        Assert.Equal(["createdAt", "errorCode", "eventKey", "finishedAt", "id", "nextAttemptAt", "status", "steps"],
            run.Select(pair => pair.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["attempts", "errorCode", "errorMessage", "nodeId", "nodeType", "status"],
            run["steps"]!.AsArray()[0]!.AsObject().Select(pair => pair.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_list_is_newest_first_and_the_limit_is_clamped_between_1_and_50()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        var ids = new List<Guid>();
        for (var i = 0; i < 52; i++)
        {
            ids.Add(await SeedFinishedRunAsync(host, area.Id, Start.AddMinutes(i)));
        }

        var newestFirst = ids.AsEnumerable().Reverse().ToList();
        var byDefault = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!;
        var three = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs?limit=3"))!;
        var zero = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs?limit=0"))!;
        var negative = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs?limit=-4"))!;
        var huge = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs?limit=1000"))!;

        Assert.Equal(newestFirst.Take(20), byDefault.Select(r => r.Id));
        Assert.Equal(newestFirst.Take(3), three.Select(r => r.Id));
        Assert.Equal(newestFirst.Take(1), zero.Select(r => r.Id));
        Assert.Equal(newestFirst.Take(1), negative.Select(r => r.Id));
        Assert.Equal(newestFirst.Take(50), huge.Select(r => r.Id));
    }

    [Fact]
    public async Task A_scheduled_poll_that_found_nothing_does_not_appear_in_the_history()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        var event1 = new PolledEvent("issue-1", JsonDocument.Parse("""{"title":"Crash"}""").RootElement.Clone());

        // Three ticks of a 60 s poll: the first finds an issue, the next two find the same one again.
        var acting = await QueuePollAsync(host, area.Id, Start);
        await QueuePollAsync(host, area.Id, Start.AddMinutes(1));
        await QueuePollAsync(host, area.Id, Start.AddMinutes(2));
        var now = Start.AddMinutes(3);

        Assert.Equal(["issue-1"], await SettleNextAsync(host, area.Id, event1, now));
        Assert.Empty(await SettleNextAsync(host, area.Id, event1, now));
        Assert.Empty(await SettleNextAsync(host, area.Id, event1, now));

        // The list holds the execution and not the two polls that did nothing: with limit 50 and a
        // tick every minute, the empty ones would have pushed it out of the history within the hour.
        var runs = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs?limit=50"))!;
        var run = Assert.Single(runs);
        Assert.Equal(acting, run.Id);
        Assert.Equal("succeeded", run.Status);
        Assert.StartsWith("poll:", run.EventKey);
        Assert.Equal("trigger", Assert.Single(run.Steps).NodeId);
    }

    [Fact]
    public async Task A_dead_letter_is_listed_apart_and_read_alone_with_its_failed_step_and_error()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        await SeedFinishedRunAsync(host, area.Id, Start);
        var dead = await SeedDeadLetterAsync(host, area.Id, Start.AddMinutes(1));

        var listed = Assert.Single((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/dead-letters"))!);
        var read = (await client.GetFromJsonAsync<RunResponse>($"/areas/{area.Id}/runs/{dead}"))!;

        foreach (var run in new[] { listed, read })
        {
            Assert.Equal((dead, "dead_letter", "transient_error"), (run.Id, run.Status, run.ErrorCode));
            var step = Assert.Single(run.Steps);
            Assert.Equal(("trigger", "failed", 4, "transient_error"), (step.NodeId, step.Status, step.Attempts, step.ErrorCode));
            Assert.Equal("The service answered 503.", step.ErrorMessage);
        }

        // The full history still holds both runs, each with its own error code.
        var runs = (await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/runs"))!;
        Assert.Equal([("dead_letter", "transient_error"), ("succeeded", null)], runs.Select(r => (r.Status, r.ErrorCode)));
    }

    [Fact]
    public async Task An_unknown_run_or_one_of_another_automation_or_user_gets_404_and_is_not_replayed()
    {
        using var host = Host;
        var owner = await LoggedInAsync(host);
        var area = await CreateAreaAsync(owner);
        var otherArea = await CreateAreaAsync(owner);
        var dead = await SeedDeadLetterAsync(host, area.Id, Start);
        var other = await LoggedInAsync(host);

        foreach (var (client, path) in new[]
                 {
                     (owner, $"/areas/{area.Id}/runs/{Guid.NewGuid()}"),
                     (owner, $"/areas/{otherArea.Id}/runs/{dead}"),
                     (other, $"/areas/{area.Id}/runs/{dead}"),
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{path}/replay", null)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/areas/{area.Id}/dead-letters")).StatusCode);

        var run = (await owner.GetFromJsonAsync<RunResponse>($"/areas/{area.Id}/runs/{dead}"))!;
        Assert.Equal("dead_letter", run.Status);
    }

    [Fact]
    public async Task Replaying_a_run_that_is_not_a_dead_letter_gets_409_and_leaves_it_as_it_was()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        var finished = await SeedFinishedRunAsync(host, area.Id, Start);

        var response = await client.PostAsync($"/areas/{area.Id}/runs/{finished}/replay", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<ProblemDetails>())!;
        Assert.Equal(AreaEndpoints.RunNotDeadLetter, ((JsonElement)problem.Extensions["code"]!).GetString());
        Assert.Equal("succeeded", ((JsonElement)problem.Extensions["runStatus"]!).GetString());
        Assert.StartsWith("Seule une exécution en dead_letter", problem.Detail);

        var run = (await client.GetFromJsonAsync<RunResponse>($"/areas/{area.Id}/runs/{finished}"))!;
        Assert.Equal(("succeeded", 2), (run.Status, run.Steps.Length));
        Assert.Empty((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/dead-letters"))!);
    }

    [Fact]
    public async Task A_replay_takes_the_workflow_as_it_is_now_since_the_cause_may_have_been_in_it()
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);
        var dead = await SeedDeadLetterAsync(host, area.Id, Start);
        (await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(Definition: NotifyingWorkflow))).EnsureSuccessStatusCode();

        (await client.PostAsync($"/areas/{area.Id}/runs/{dead}/replay", null)).EnsureSuccessStatusCode();

        using var scope = host.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<AreaDb>().Runs.SingleAsync(r => r.Id == dead);
        Assert.True(JsonElement.DeepEquals(NotifyingWorkflow, row.DefinitionSnapshot));
        Assert.Equal("queued", row.Status);
        Assert.NotNull(row.NextAttemptAt);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("")]
    public async Task A_limit_that_is_not_a_whole_number_gets_400_with_a_problem_detail(string limit)
    {
        using var host = Host;
        var client = await LoggedInAsync(host);
        var area = await CreateAreaAsync(client);

        var response = await client.GetAsync($"/areas/{area.Id}/runs?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("limit", problem.Errors.Keys);
        var codes = ((JsonElement)problem.Extensions["codes"]!).Deserialize<Dictionary<string, string[]>>()!;
        Assert.Equal(["invalid_limit"], codes["limit"]);
    }

    internal static async Task<HttpClient> LoggedInAsync(WebApplicationFactory<Program> host)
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

    internal static async Task<AreaResponse> CreateAreaAsync(HttpClient client, JsonElement? definition = null)
    {
        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Every 5 minutes", definition ?? Workflow));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
    }

    // What the scheduler leaves for a tick: a queued run keyed on the tick it claimed, with no event yet.
    private static async Task<Guid> QueuePollAsync(WebApplicationFactory<Program> host, Guid areaId, DateTimeOffset dueAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var run = new Run
        {
            AreaId = areaId,
            EventKey = PollRun.EventKey(dueAt),
            DefinitionSnapshot = Workflow,
            TriggerOutput = PollRun.NoOutput,
            Status = "queued",
            NextAttemptAt = dueAt,
            CreatedAt = dueAt,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run.Id;
    }

    // The worker's recording of one poll that returned <paramref name="polled"/>, through the real queue.
    private static async Task<IReadOnlyList<string>> SettleNextAsync(
        WebApplicationFactory<Program> host, Guid areaId, PolledEvent polled, DateTimeOffset now)
    {
        using var scope = host.Services.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<IRunQueue>();
        await using var claimed = await queue.TakeNextAsync(now, CancellationToken.None);
        Assert.NotNull(claimed);
        Assert.Equal(areaId, claimed!.Run.AreaId);

        var step = new PollStep("trigger", "timer.every_x_minutes", Workflow.GetProperty("trigger").GetProperty("params"), 1);
        return await claimed.SucceedAsync(step, [polled], null, now, CancellationToken.None);
    }

    // What the worker leaves behind for a run that ended: two steps, the second one failed.
    private static async Task<Guid> SeedFinishedRunAsync(WebApplicationFactory<Program> host, Guid areaId, DateTimeOffset createdAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var run = new Run
        {
            AreaId = areaId,
            EventKey = "poll:test",
            DefinitionSnapshot = Workflow,
            TriggerOutput = JsonDocument.Parse("{}").RootElement,
            Status = "succeeded",
            CreatedAt = createdAt,
            FinishedAt = createdAt.AddSeconds(5),
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();

        db.RunSteps.AddRange(
            new RunStep
            {
                RunId = run.Id,
                NodeId = "has_time",
                NodeType = "core.condition",
                Status = "succeeded",
                Attempts = 1,
                IdempotencyKey = $"{run.Id}:has_time",
                StartedAt = createdAt.AddSeconds(1),
            },
            new RunStep
            {
                RunId = run.Id,
                NodeId = "alert",
                NodeType = "discord.send_message",
                Status = "failed",
                Attempts = 3,
                IdempotencyKey = $"{run.Id}:alert",
                ErrorCode = "http_500",
                ErrorMessage = "The channel is gone.",
                StartedAt = createdAt.AddSeconds(2),
            });
        await db.SaveChangesAsync();
        return run.Id;
    }

    // What the worker leaves behind for a poll that failed on all four attempts.
    private static async Task<Guid> SeedDeadLetterAsync(WebApplicationFactory<Program> host, Guid areaId, DateTimeOffset createdAt)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        var run = new Run
        {
            AreaId = areaId,
            EventKey = PollRun.EventKey(createdAt),
            DefinitionSnapshot = Workflow,
            TriggerOutput = PollRun.NoOutput,
            Status = "dead_letter",
            ErrorCode = "transient_error",
            CreatedAt = createdAt,
            FinishedAt = createdAt.AddMinutes(1),
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();

        db.RunSteps.Add(new RunStep
        {
            RunId = run.Id,
            NodeId = "trigger",
            NodeType = "timer.every_x_minutes",
            Status = "failed",
            Attempts = 4,
            IdempotencyKey = $"{run.Id}:trigger",
            ErrorCode = "transient_error",
            ErrorMessage = "The service answered 503.",
            StartedAt = createdAt,
        });
        await db.SaveChangesAsync();
        return run.Id;
    }
}

/// <summary>
/// A dead letter replayed through the API and executed by the real worker, on a database of its own: the
/// worker takes any due run, so runs other tests leave queued would be taken along. Needs Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RunReplayTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    [Fact]
    public async Task A_dead_letter_replayed_after_its_cause_is_gone_runs_its_reaction_exactly_once()
    {
        using var host = RunHistoryTests.WithoutEngine(api.Factory);
        var client = await RunHistoryTests.LoggedInAsync(host);
        var area = await RunHistoryTests.CreateAreaAsync(client, RunHistoryTests.NotifyingWorkflow);
        var trigger = new BreakableTrigger();
        var notify = new CountingReaction();
        var clock = new TestClock(DateTimeOffset.UtcNow.AddMinutes(1));
        var worker = new RunWorker(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            new TestRegistry(trigger, notify),
            clock,
            host.Services.GetRequiredService<IOptions<EngineOptions>>(),
            NullLogger<RunWorker>.Instance);

        // Every attempt fails: the run waits, is retried, and ends in dead_letter after the fourth.
        var queued = (await (await client.PostAsync($"/areas/{area.Id}/runs", null)).Content.ReadFromJsonAsync<RunQueuedResponse>())!;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            Assert.True(await worker.PassAsync(CancellationToken.None));
            clock.Advance(TimeSpan.FromMinutes(2));
        }
        Assert.False(await worker.PassAsync(CancellationToken.None));

        var dead = Assert.Single((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/dead-letters"))!);
        Assert.Equal((queued.Id, "transient_error"), (dead.Id, dead.ErrorCode));
        Assert.Equal(("trigger", 4), (dead.Steps.Single().NodeId, dead.Steps.Single().Attempts));
        Assert.Equal(4, trigger.Polls);
        Assert.Empty(notify.Calls);

        trigger.Broken = false;
        var replay = await client.PostAsync($"/areas/{area.Id}/runs/{queued.Id}/replay", null);

        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(new RunQueuedResponse(queued.Id, "queued"), await replay.Content.ReadFromJsonAsync<RunQueuedResponse>());
        var requeued = (await client.GetFromJsonAsync<RunResponse>($"/areas/{area.Id}/runs/{queued.Id}"))!;
        Assert.Equal(("queued", (string?)null, (DateTimeOffset?)null), (requeued.Status, requeued.ErrorCode, requeued.FinishedAt));
        Assert.Empty(requeued.Steps);

        Assert.True(await worker.PassAsync(CancellationToken.None));

        // The same run, so the reaction got the key it would have had the first time.
        var call = Assert.Single(notify.Calls);
        Assert.Equal($"{queued.Id}:notify", call.IdempotencyKey);
        var replayed = (await client.GetFromJsonAsync<RunResponse>($"/areas/{area.Id}/runs/{queued.Id}"))!;
        Assert.Equal(("succeeded", (string?)null), (replayed.Status, replayed.ErrorCode));
        // Sorted: the test clock stands still, so both steps share one started_at.
        Assert.Equal([("notify", "succeeded", 1), ("trigger", "succeeded", 1)],
            replayed.Steps.Select(s => (s.NodeId, s.Status, s.Attempts)).Order());
        Assert.Empty((await client.GetFromJsonAsync<RunResponse[]>($"/areas/{area.Id}/dead-letters"))!);

        // Neither a second replay nor a later poll that reports the same event runs it again.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/areas/{area.Id}/runs/{queued.Id}/replay", null)).StatusCode);
        (await client.PostAsync($"/areas/{area.Id}/runs", null)).EnsureSuccessStatusCode();
        Assert.True(await worker.PassAsync(CancellationToken.None));
        Assert.False(await worker.PassAsync(CancellationToken.None));
        Assert.Single(notify.Calls);
    }

    // Stands in for timer.every_x_minutes: fails like an unreachable service until the test repairs it,
    // then reports the same event on every poll.
    private sealed class BreakableTrigger : ITriggerNode
    {
        public bool Broken { get; set; } = true;

        public int Polls { get; private set; }

        public string Type => "timer.every_x_minutes";

        public string ServiceId => "timer";

        public NodeKind Kind => NodeKind.Trigger;

        public string Description => "A trigger the test breaks and repairs.";

        public Type ParametersType => typeof(JsonElement);

        public Type OutputType => typeof(JsonElement);

        public TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct)
        {
            Polls++;
            if (Broken)
            {
                throw new TransientNodeException("The service answered 503.");
            }
            return Task.FromResult(new PollResult([new TriggerEvent("tick-1", new { fired_at = "2026-12-07T10:00:00Z" })], null));
        }
    }

    // Stands in for ntfy.send_notification and keeps every context it ran with.
    private sealed class CountingReaction : IReactionNode
    {
        public List<ReactionContext> Calls { get; } = [];

        public string Type => "ntfy.send_notification";

        public string ServiceId => "ntfy";

        public NodeKind Kind => NodeKind.Reaction;

        public string Description => "A reaction the test counts.";

        public Type ParametersType => typeof(JsonElement);

        public Type OutputType => typeof(JsonElement);

        public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

        public Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
        {
            Calls.Add(ctx);
            return Task.FromResult(new JsonObject { ["message_id"] = "m-1" });
        }
    }

    private sealed class TestRegistry(params INodeType[] nodes) : INodeRegistry
    {
        public IReadOnlyList<ServiceInfo> Services => [];

        public IReadOnlyList<INodeType> Nodes => nodes;

        public INodeType? Find(string type) => nodes.FirstOrDefault(node => node.Type == type);

        public IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind) =>
            nodes.Where(node => node.ServiceId == serviceId && node.Kind == kind);
    }
}
