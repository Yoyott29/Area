using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Area.Engine.Scheduling;

public sealed class SchedulerStore(AreaDb db) : ISchedulerStore
{
    public async Task<IReadOnlyList<DueArea>> FindDueAsync(DateTimeOffset now, int limit, CancellationToken ct) =>
        await db.Areas
            .AsNoTracking()
            .Where(PollSchedule.IsDue(now))
            .OrderBy(a => a.NextPollAt)
            .Take(limit)
            .Select(a => new DueArea(a.Id, a.NextPollAt, a.PollIntervalSeconds))
            .ToListAsync(ct);

    public async Task<bool> TryClaimAsync(DueArea area, DateTimeOffset nextPollAt, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            // Compare-and-set on next_poll_at. A replica that read the same row waits on the row
            // lock, then sees the new next_poll_at and updates nothing: one tick, one run.
            var claimed = await db.Areas
                .Where(a => a.Id == area.Id && a.Enabled && a.NextPollAt == area.NextPollAt)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.NextPollAt, nextPollAt), ct);
            if (claimed == 0)
            {
                return false;
            }

            // Read under the lock the update holds, so the snapshot is the definition of the claimed tick.
            var definition = await db.Areas
                .Where(a => a.Id == area.Id)
                .Select(a => a.Definition)
                .SingleAsync(ct);

            db.Runs.Add(new Run
            {
                AreaId = area.Id,
                EventKey = PollRun.EventKey(area.NextPollAt),
                DefinitionSnapshot = definition,
                TriggerOutput = PollRun.NoOutput,
                Status = "queued",
                NextAttemptAt = now,
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        finally
        {
            // One store serves a whole pass: a run left tracked by a failed claim would be
            // inserted again by the next claim's SaveChanges.
            db.ChangeTracker.Clear();
        }
    }
}
