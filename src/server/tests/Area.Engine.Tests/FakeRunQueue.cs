using System.Text.Json;
using Area.Engine.Runs;

namespace Area.Engine.Tests;

/// <summary>A run the worker finished successfully, as the queue saw it.</summary>
public sealed record RecordedSuccess(PollStep Step, IReadOnlyList<PolledEvent> Events, JsonElement? Cursor, DateTimeOffset Now);

/// <summary>A run the worker gave up on for this attempt, with the retry decision it made.</summary>
public sealed record RecordedFailure(PollStep? Step, RetryDecision Decision, string Message, DateTimeOffset Now);

/// <summary>A run closed by FinishRunAsync, with the outcome the worker decided.</summary>
public sealed record RecordedFinish(Guid RunId, string Status, string? ErrorCode, DateTimeOffset Now, DateTimeOffset? RetryAt = null);

/// <summary>
/// The runs table in memory. A claimed run records what the worker decided about it, so a test
/// reads the decisions back instead of asking a database. The SQL that makes those decisions
/// stick is covered by the integration tests.
/// </summary>
public sealed class FakeRunQueue : IRunQueue
{
    /// <summary>The runs a pass may take, oldest first.</summary>
    public List<QueuedRun> Due { get; } = [];

    /// <summary>
    /// The keys a successful write reports as acted on, whatever the worker handed over. The real
    /// queue reports one at most, so a test that sets several is describing a queue that cannot exist.
    /// </summary>
    public List<string> NewKeys { get; set; } = [];

    /// <summary>Set to make the write-back fail, the way a database error does mid-record.</summary>
    public Exception? RecordingFailsWith { get; set; }

    public List<RecordedSuccess> Successes { get; } = [];

    public List<RecordedFailure> Failures { get; } = [];

    /// <summary>Reaction steps in the order the worker recorded them.</summary>
    public List<ReactionStep> Reactions { get; } = [];

    /// <summary>One entry per FinishRunAsync call, in call order.</summary>
    public List<RecordedFinish> Finishes { get; } = [];

    /// <summary>The runs taken again after their poll, in the order ResumeAsync saw them.</summary>
    public List<Guid> Resumed { get; } = [];

    public Task<IClaimedRun?> TakeNextAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (Due.Count == 0)
        {
            return Task.FromResult<IClaimedRun?>(null);
        }

        var run = Due[0];
        Due.RemoveAt(0);
        return Task.FromResult<IClaimedRun?>(new ClaimedRun(this, run));
    }

    public QueuedRun Queue(
        Guid areaId, JsonElement definition, int attempts = 0, JsonElement? cursor = null, ResumeState? resume = null, int? retryMaxAttempts = null)
    {
        var run = new QueuedRun(Guid.NewGuid(), areaId, Guid.NewGuid(), definition, cursor, attempts, resume, retryMaxAttempts);
        Due.Add(run);
        return run;
    }

    private sealed class ClaimedRun(FakeRunQueue queue, QueuedRun run) : IClaimedRun
    {
        public QueuedRun Run => run;

        public Task<IReadOnlyList<string>> SucceedAsync(
            PollStep step,
            IReadOnlyList<PolledEvent> events,
            JsonElement? nextCursor,
            DateTimeOffset now,
            CancellationToken ct,
            bool reactionsFollow = false)
        {
            queue.Successes.Add(new RecordedSuccess(step, events, nextCursor, now));
            if (queue.RecordingFailsWith is { } failure)
            {
                throw failure;
            }

            return Task.FromResult<IReadOnlyList<string>>(queue.NewKeys);
        }

        public Task FailAsync(PollStep? step, RetryDecision decision, string message, DateTimeOffset now, CancellationToken ct)
        {
            queue.Failures.Add(new RecordedFailure(step, decision, message, now));
            return Task.CompletedTask;
        }

        public Task RecordReactionAsync(ReactionStep step, DateTimeOffset now, CancellationToken ct)
        {
            queue.Reactions.Add(step);
            return Task.CompletedTask;
        }

        public Task ResumeAsync(DateTimeOffset now, CancellationToken ct)
        {
            queue.Resumed.Add(run.RunId);
            return Task.CompletedTask;
        }

        public Task FinishRunAsync(RunOutcome outcome, DateTimeOffset now, CancellationToken ct)
        {
            queue.Finishes.Add(new RecordedFinish(run.RunId, outcome.Status, outcome.ErrorCode, now, outcome.RetryAt));
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
