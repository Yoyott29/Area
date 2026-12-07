using System.Text.Json;

namespace Area.Engine.Runs;

/// <summary>A run taken from the queue, with what its poll needs.</summary>
/// <param name="Cursor">Where the last poll of the area stopped; null before the first one.</param>
/// <param name="Attempts">Attempts already made, 0 for a run that never ran.</param>
public sealed record QueuedRun(Guid RunId, Guid AreaId, Guid UserId, JsonElement Definition, JsonElement? Cursor, int Attempts);

/// <summary>The trigger step of a run, as it is written to run_steps.</summary>
public sealed record PollStep(string NodeId, string NodeType, JsonElement Input, int Attempt);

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
    /// Writes the step, one seen_events row per key the area never saw, the new cursor when
    /// there is one, and marks the run succeeded, in one transaction. Returns the new keys.
    /// </summary>
    Task<IReadOnlyList<string>> SucceedAsync(
        PollStep step,
        IReadOnlyList<PolledEvent> events,
        JsonElement? nextCursor,
        DateTimeOffset now,
        CancellationToken ct);

    /// <summary>Writes the failed step, when there is a node to attribute it to, and either
    /// schedules the next attempt or dead-letters the run.</summary>
    Task FailAsync(PollStep? step, RetryDecision decision, string message, DateTimeOffset now, CancellationToken ct);
}
