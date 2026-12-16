using System.Text.Json;

namespace Area.Engine.Runs;

/// <summary>A run taken from the queue, with what its poll needs.</summary>
/// <param name="Cursor">Where the last poll of the area stopped; null before the first one.</param>
/// <param name="Attempts">Attempts already made, 0 for a run that never ran.</param>
public sealed record QueuedRun(Guid RunId, Guid AreaId, Guid UserId, JsonElement Definition, JsonElement? Cursor, int Attempts)
{
    /// <summary>Started by POST /areas/{id}/runs (event_key "manual:..."): the trigger is polled with
    /// Manual = true and the run acts on the first polled event even when it was already seen.</summary>
    public bool Manual { get; init; }

    /// <summary>The area's name, for the failure email.</summary>
    public string AreaName { get; init; } = "";
}

/// <summary>The prefix of the event_key of a run queued by POST /areas/{id}/runs.</summary>
public static class ManualRun
{
    public const string Prefix = "manual:";

    public static bool Is(string eventKey) => eventKey.StartsWith(Prefix, StringComparison.Ordinal);
}

/// <summary>The trigger step of a run, as it is written to run_steps.</summary>
public sealed record PollStep(string NodeId, string NodeType, JsonElement Input, int Attempt);

/// <summary>
/// A step after the trigger as it is written to run_steps: a reaction once it has run or failed, the
/// core.condition once it has been evaluated (its output is { result, branch }), or the core.notify
/// step of a failure email.
/// </summary>
/// <param name="Attempts">1, or 2 when settings.retryOnFailure tried a failed reaction again.</param>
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
    /// A manual run acts on the first polled event even when every one was already seen (it is not
    /// inserted again). A manual run whose poll returned no event fails with a trigger step no_event.
    /// </para>
    /// <para>
    /// A run that acted on nothing is deleted, with its steps, unless it is a manual run, which the
    /// user was told about and stays in the history. A run that acted gets its trigger step, which
    /// lists every polled event, and the acted event's output as trigger_output; it is marked
    /// running when <paramref name="continues"/> (nodes follow, <see cref="FinishRunAsync"/> ends it),
    /// succeeded otherwise.
    /// </para>
    /// </summary>
    Task<IReadOnlyList<string>> SucceedAsync(
        PollStep step,
        IReadOnlyList<PolledEvent> events,
        JsonElement? nextCursor,
        bool continues,
        DateTimeOffset now,
        CancellationToken ct);

    /// <summary>Writes the failed step, when there is a node to attribute it to, and either
    /// schedules the next attempt or dead-letters the run.</summary>
    Task FailAsync(PollStep? step, RetryDecision decision, string message, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Writes a reaction step as running (with its resolved input) before it executes, so a run
    /// followed live shows which node it is on. <see cref="RecordReactionAsync"/> then completes it.
    /// </summary>
    Task StartStepAsync(string nodeId, string nodeType, JsonElement? input, DateTimeOffset startedAt, CancellationToken ct);

    /// <summary>
    /// Writes one step and saves it at once, after <see cref="SucceedAsync"/> (or <see cref="FailAsync"/>)
    /// committed the run, so each node's result is kept even if a later one never gets recorded.
    /// </summary>
    Task RecordReactionAsync(ReactionStep step, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Ends the run once its nodes have run: failed, with the error_code of the earliest failed step
    /// (started_at, then id), when any step failed; succeeded otherwise. Stores the branch of the
    /// first condition evaluated and finished_at. Returns true when the run failed. A save of its own,
    /// the run's transaction having been committed by <see cref="SucceedAsync"/>.
    /// </summary>
    Task<bool> FinishRunAsync(string? branch, DateTimeOffset now, CancellationToken ct);
}
