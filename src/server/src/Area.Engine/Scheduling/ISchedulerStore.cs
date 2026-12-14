namespace Area.Engine.Scheduling;

/// <summary>An area whose poll time has come, as it was read before the claim.</summary>
public sealed record DueArea(Guid Id, DateTimeOffset NextPollAt, int PollIntervalSeconds);

/// <summary>
/// The database side of the hook scheduler. An interface so the scheduler's decisions can be
/// tested without PostgreSQL; the SQL itself is covered by the Integration tests.
/// </summary>
public interface ISchedulerStore
{
    /// <summary>The due areas, oldest poll time first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<DueArea>> FindDueAsync(DateTimeOffset now, int limit, CancellationToken ct);

    /// <summary>
    /// Moves the area's next poll from <see cref="DueArea.NextPollAt"/> to
    /// <paramref name="nextPollAt"/> and queues one poll run, in one transaction. Returns false
    /// and changes nothing when the row no longer holds that poll time: another replica claimed
    /// this tick, or the area was edited or disabled after it was read.
    /// </summary>
    Task<bool> TryClaimAsync(DueArea area, DateTimeOffset nextPollAt, DateTimeOffset now, CancellationToken ct);
}
