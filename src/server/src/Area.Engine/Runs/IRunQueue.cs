using System.Text.Json;

namespace Area.Engine.Runs;

/// <summary>A run taken from the queue, with what its poll needs.</summary>
/// <param name="Cursor">Where the last poll of the area stopped; null before the first one.</param>
/// <param name="Attempts">Attempts already made, 0 for a run that never ran.</param>
/// <param name="Resume">Set when the run's trigger already acted on an event: the run continues with its
/// reactions instead of polling again.</param>
/// <param name="RetryMaxAttempts">The attempts the automation allows now, null for the server's own setting.</param>
public sealed record QueuedRun(
    Guid RunId, Guid AreaId, Guid UserId, JsonElement Definition, JsonElement? Cursor, int Attempts, ResumeState? Resume = null,
    int? RetryMaxAttempts = null);

/// <summary>
/// Where a run whose poll already succeeded stands: the event it acts on, the outputs of the steps that
/// succeeded (never run again), and the attempts already made by the steps that did not.
/// </summary>
public sealed record ResumeState(
    JsonElement TriggerOutput,
    IReadOnlyDictionary<string, JsonElement> Succeeded,
    IReadOnlyDictionary<string, int> Attempts);

/// <summary>How a run ends once its reactions have been walked.</summary>
/// <param name="Status">'succeeded', 'failed', 'waiting_retry' or 'dead_letter'.</param>
/// <param name="RetryAt">Set for 'waiting_retry' only.</param>
public sealed record RunOutcome(string Status, string? ErrorCode, DateTimeOffset? RetryAt)
{
    public static readonly RunOutcome Succeeded = new("succeeded", null, null);
}

/// <summary>The trigger step of a run, as it is written to run_steps.</summary>
public sealed record PollStep(string NodeId, string NodeType, JsonElement Input, int Attempt);

/// <summary>
/// A step after the trigger as it is written to run_steps: a reaction once it has run or failed, or
/// the core.condition once it has been evaluated (its output is { result, branch }).
/// </summary>
/// <param name="Attempts">The attempt this record is, 1 for the first; a retry updates the same row.</param>
/// <param name="Input">The parameters after {{ }} resolution; null when they could not be resolved.</param>
/// <param name="Failure">Null for a step that succeeded.</param>
public sealed record ReactionStep(
    string NodeId,
    string NodeType,
    int Attempts,
    JsonElement? Input,
    JsonElement? Output,
    Failure? Failure,
    DateTimeOffset StartedAt);

/// <summary>One event a poll returned, its output already in the snake_case JSON of about.json.</summary>
public sealed record PolledEvent(string Key, JsonElement Output);

/// <summary>
/// The database side of the run worker. An interface so the worker's decisions can be tested
/// without PostgreSQL; the SQL itself is covered by the Integration tests.
/// </summary>
public interface IRunQueue
{
    /// <summary>
    /// Locks the oldest queued or retrying run whose attempt is due, or returns null. The lock
    /// lasts until the run is completed or failed; disposing it before that puts the run back
    /// exactly as it was, so a worker that dies mid-poll loses nothing.
    /// </summary>
    Task<IClaimedRun?> TakeNextAsync(DateTimeOffset now, CancellationToken ct);
}

public interface IClaimedRun : IAsyncDisposable
{
    QueuedRun Run { get; }

    /// <summary>
    /// Settles a poll that answered, in one transaction, and returns the key of the event this run
    /// acts on: the first one, in the trigger's order, whose seen_events insert the area had never
    /// made. The list holds that one key, or none when every polled event was already seen.
    /// <para>
    /// An unseen event the run does not act on is left out of seen_events, and the trigger's new
    /// cursor is not stored while such an event remains: the trigger reports it again on a later
    /// poll, which acts on it. Otherwise the cursor is stored; a null one keeps the old.
    /// </para>
    /// <para>
    /// A run that acted on nothing is deleted, with its steps, unless it is a manual or webhook
    /// run, whose id the caller was given and which stays in the history. A run that acted is marked succeeded and
    /// gets its trigger step, which lists every polled event.
    /// </para>
    /// </summary>
    /// <para>
    /// With <paramref name="reactionsFollow"/>, a run that acted is left 'running' with a lease in
    /// next_attempt_at instead: <see cref="FinishRunAsync"/> closes it once its reactions have run, and a
    /// worker that dies before that hands it back to the queue when the lease ends.
    /// </para>
    Task<IReadOnlyList<string>> SucceedAsync(
        PollStep step,
        IReadOnlyList<PolledEvent> events,
        JsonElement? nextCursor,
        DateTimeOffset now,
        CancellationToken ct,
        bool reactionsFollow = false);

    /// <summary>
    /// Takes a run whose poll already acted (<see cref="QueuedRun.Resume"/> is set): marks it 'running'
    /// with a lease, the same way <see cref="SucceedAsync"/> does, and commits, without polling again.
    /// </summary>
    Task ResumeAsync(DateTimeOffset now, CancellationToken ct);

    /// <summary>Writes the failed step, when there is a node to attribute it to, and either
    /// schedules the next attempt or dead-letters the run.</summary>
    Task FailAsync(PollStep? step, RetryDecision decision, string message, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Writes one reaction step and saves it at once, after <see cref="SucceedAsync"/> committed the
    /// run, so each reaction's result is kept even if a later one never gets recorded.
    /// </summary>
    Task RecordReactionAsync(ReactionStep step, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Closes the run once its reactions have been walked: succeeded, failed (a permanent error),
    /// waiting_retry until <see cref="RunOutcome.RetryAt"/> (a transient error with attempts left) or
    /// dead_letter (a transient error that used its last attempt). Like <see cref="RecordReactionAsync"/>
    /// it is a save of its own, the run's transaction having been committed already.
    /// </summary>
    Task FinishRunAsync(RunOutcome outcome, DateTimeOffset now, CancellationToken ct);
}
