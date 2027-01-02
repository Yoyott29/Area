using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Area.Engine.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Area.Engine.Tests;

/// <summary>
/// The worker's decisions, without PostgreSQL: what it writes when a trigger answers, and what it
/// decides when it does not. What makes those decisions survive a crash or a second replica is the
/// SQL, and the integration tests cover that part.
/// </summary>
public sealed class RunWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
    private const string TriggerType = "timer.every_x_minutes";
    private static readonly Guid AreaId = Guid.NewGuid();

    /// <summary>A workflow of one timer trigger, the shape explorations/area-format documents.</summary>
    private static readonly JsonElement Definition = Json(
        """{"schemaVersion":1,"trigger":{"id":"trigger","type":"timer.every_x_minutes","params":{"minutes":5}}}""");

    private readonly ManualClock _clock = new(Now);
    private readonly FakeRunQueue _queue = new();
    private readonly EngineOptions _options = new();

    /// <summary>What the trigger of this test does. Each test replaces it instead of subclassing.</summary>
    private Func<TriggerContext, CancellationToken, Task<PollResult>> _poll = (_, _) => Task.FromResult(new PollResult([], null));

    private FakeTrigger _trigger = null!;

    [Fact]
    public async Task A_pass_with_nothing_queued_claims_nothing_and_asks_for_a_rest()
    {
        Assert.False(await Worker().PassAsync(CancellationToken.None));
        Assert.Empty(_trigger.Calls);
    }

    [Fact]
    public async Task A_successful_poll_writes_the_step_its_events_and_the_cursor_the_trigger_left()
    {
        _queue.Queue(AreaId, Definition);
        _queue.NewKeys = ["tick-1"];
        _poll = (_, _) => Task.FromResult(new PollResult(
            [new TriggerEvent("tick-1", new { text = "hello" })],
            Json("""{"after":"2026-12-07T10:00:00Z"}""")));

        Assert.True(await Worker().PassAsync(CancellationToken.None));

        var written = Assert.Single(_queue.Successes);
        Assert.Equal("trigger", written.Step.NodeId);
        Assert.Equal(TriggerType, written.Step.NodeType);
        Assert.Equal(1, written.Step.Attempt);
        Assert.Equal(Now, written.Now);

        var pollEvent = Assert.Single(written.Events);
        Assert.Equal("tick-1", pollEvent.Key);
        Assert.True(JsonElement.DeepEquals(Json("""{"text":"hello"}"""), pollEvent.Output));
        Assert.True(JsonElement.DeepEquals(Json("""{"after":"2026-12-07T10:00:00Z"}"""), written.Cursor!.Value));
    }

    [Fact]
    public async Task A_trigger_that_remembers_nothing_hands_over_no_cursor()
    {
        _queue.Queue(AreaId, Definition, cursor: Json("""{"after":"old"}"""));

        Assert.True(await Worker().PassAsync(CancellationToken.None));

        // The queue keeps the old cursor when it gets null: forgetting where an incremental
        // trigger stopped would make it replay events it already reported.
        Assert.Null(Assert.Single(_queue.Successes).Cursor);
    }

    [Fact]
    public async Task The_poll_sees_the_parameters_and_the_cursor_the_area_saved()
    {
        var cursor = Json("""{"after":"yesterday"}""");
        var run = _queue.Queue(AreaId, Definition, cursor: cursor);

        await Worker().PassAsync(CancellationToken.None);

        var ctx = Assert.Single(_trigger.Calls);
        Assert.Equal(AreaId, ctx.AreaId);
        Assert.Equal(run.UserId, ctx.UserId);
        Assert.True(JsonElement.DeepEquals(Json("""{"minutes":5}"""), ctx.Parameters));
        Assert.True(JsonElement.DeepEquals(cursor, ctx.Cursor!.Value));
    }

    [Fact]
    public async Task A_retry_writes_its_step_under_the_next_attempt_number()
    {
        _queue.Queue(AreaId, Definition, attempts: 2);
        _poll = (_, _) => Task.FromException<PollResult>(new TransientNodeException("rate limited"));

        Assert.True(await Worker().PassAsync(CancellationToken.None));

        Assert.Equal(3, Assert.Single(_queue.Failures).Step!.Attempt);
    }

    [Fact]
    public async Task A_trigger_type_nobody_registered_is_permanent_and_reaches_no_connector()
    {
        _queue.Queue(AreaId, Definition);

        Assert.True(await Worker(registry: new FakeRegistry()).PassAsync(CancellationToken.None));

        var failure = Assert.Single(_queue.Failures);
        Assert.Equal("unknown_trigger", failure.Decision.ErrorCode);
        Assert.True(failure.Decision.DeadLetter);
        Assert.Empty(_trigger.Calls);
    }

    [Fact]
    public async Task A_definition_without_a_trigger_is_dead_lettered_without_a_step_to_blame()
    {
        _queue.Queue(AreaId, Json("""{"schemaVersion":1}"""));

        Assert.True(await Worker().PassAsync(CancellationToken.None));

        var failure = Assert.Single(_queue.Failures);
        Assert.Null(failure.Step);
        Assert.Equal("invalid_definition", failure.Decision.ErrorCode);
        Assert.True(failure.Decision.DeadLetter);
        Assert.Empty(_trigger.Calls);
    }

    [Fact]
    public async Task A_permanent_failure_goes_to_the_dead_letters_on_its_first_attempt()
    {
        _queue.Queue(AreaId, Definition);
        _poll = (_, _) => Task.FromException<PollResult>(new PermanentNodeException("no_access", "The user revoked the token."));

        await Worker().PassAsync(CancellationToken.None);

        var failure = Assert.Single(_queue.Failures);
        Assert.Equal("no_access", failure.Decision.ErrorCode);
        Assert.True(failure.Decision.DeadLetter);
    }

    [Fact]
    public async Task The_last_attempt_of_a_retryable_failure_goes_to_the_dead_letters()
    {
        _queue.Queue(AreaId, Definition, attempts: _options.Retry.MaxAttempts - 1);
        _poll = (_, _) => Task.FromException<PollResult>(new HttpRequestException("connection reset"));

        await Worker().PassAsync(CancellationToken.None);

        Assert.True(Assert.Single(_queue.Failures).Decision.DeadLetter);
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, false)]
    [InlineData(2, 1, true)]
    [InlineData(6, 4, false)]
    [InlineData(6, 5, true)]
    public async Task The_attempts_an_automation_chose_replace_the_servers_own_setting(int chosen, int alreadyMade, bool deadLetter)
    {
        _queue.Queue(AreaId, Definition, attempts: alreadyMade, retryMaxAttempts: chosen);
        _poll = (_, _) => Task.FromException<PollResult>(new HttpRequestException("connection reset"));

        await Worker().PassAsync(CancellationToken.None);

        Assert.Equal(deadLetter, Assert.Single(_queue.Failures).Decision.DeadLetter);
    }

    [Fact]
    public async Task A_retryable_failure_waits_the_backoff_and_the_wait_grows_by_the_configured_factor()
    {
        _options.Retry.Jitter = 0;
        _queue.Queue(AreaId, Definition, attempts: 0);
        _queue.Queue(AreaId, Definition, attempts: 1);
        _poll = (_, _) => Task.FromException<PollResult>(new HttpRequestException("connection reset"));

        var worker = Worker();
        await worker.PassAsync(CancellationToken.None);
        await worker.PassAsync(CancellationToken.None);

        Assert.Equal([Now.AddSeconds(5), Now.AddSeconds(15)], _queue.Failures.Select(f => f.Decision.RetryAt));
    }

    [Fact]
    public async Task A_service_that_names_a_longer_wait_than_our_backoff_is_obeyed()
    {
        _queue.Queue(AreaId, Definition);
        _poll = (_, _) => Task.FromException<PollResult>(new TransientNodeException("rate limited", TimeSpan.FromMinutes(9)));

        await Worker().PassAsync(CancellationToken.None);

        var failure = Assert.Single(_queue.Failures);
        Assert.Equal("transient_error", failure.Decision.ErrorCode);
        Assert.Equal(Now.AddMinutes(9), failure.Decision.RetryAt);
    }

    [Fact]
    public async Task A_trigger_that_never_answers_is_a_timeout_and_is_retried_like_any_transient_failure()
    {
        _queue.Queue(AreaId, Definition);
        _poll = async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new PollResult([], null);
        };

        var pass = Worker().PassAsync(CancellationToken.None);
        await WaitUntil(() => _trigger.Calls.Count > 0);
        _clock.Advance(TimeSpan.FromSeconds(_options.NodeTimeoutSeconds + 1));
        Assert.True(await pass);

        var failure = Assert.Single(_queue.Failures);
        Assert.Equal("timeout", failure.Decision.ErrorCode);
        Assert.False(failure.Decision.DeadLetter);
    }

    [Fact]
    public async Task A_database_error_while_recording_is_not_charged_to_the_trigger()
    {
        _queue.Queue(AreaId, Definition);
        _queue.RecordingFailsWith = new InvalidOperationException("connection lost");
        _poll = (_, _) => Task.FromResult(new PollResult([new TriggerEvent("tick-1", new { text = "hello" })], null));

        // The poll answered: the run must be taken again, not failed against the connector.
        await Assert.ThrowsAsync<InvalidOperationException>(() => Worker().PassAsync(CancellationToken.None));

        Assert.Single(_queue.Successes);
        Assert.Empty(_queue.Failures);
    }

    private RunWorker Worker(INodeRegistry? registry = null)
    {
        _trigger = new FakeTrigger(TriggerType, _poll);
        registry ??= new FakeRegistry(_trigger);

        var services = new ServiceCollection()
            .AddSingleton<IRunQueue>(_queue)
            .AddSingleton<INodeRegistry>(registry)
            .BuildServiceProvider();

        return new RunWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            registry,
            _clock,
            Options.Create(_options),
            NullLogger<RunWorker>.Instance);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5);
        }

        Assert.True(condition(), "The worker never reached the point the test was waiting for.");
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();
}
