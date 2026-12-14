using System.Linq.Expressions;
using Area.Infrastructure.Entities;

namespace Area.Engine.Scheduling;

/// <summary>When an area must be polled. The query and the tests share these two rules.</summary>
public static class PollSchedule
{
    /// <summary>
    /// The one definition of "due". An expression, not a method, so PostgreSQL evaluates it and
    /// can answer from the partial index areas_due_idx, which only holds enabled areas.
    /// </summary>
    public static Expression<Func<AreaRow, bool>> IsDue(DateTimeOffset now) =>
        a => a.Enabled && a.NextPollAt <= now;

    /// <summary>
    /// The first poll time strictly after <paramref name="now"/> that is a whole number of
    /// intervals after <paramref name="previous"/>. Polls missed while the server was down are
    /// skipped rather than fired back to back, and the area keeps its own rhythm.
    /// </summary>
    public static DateTimeOffset Next(DateTimeOffset previous, TimeSpan interval, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);

        var elapsed = now - previous;
        var intervals = elapsed < TimeSpan.Zero ? 1 : elapsed.Ticks / interval.Ticks + 1;
        return previous + TimeSpan.FromTicks(interval.Ticks * intervals);
    }
}
