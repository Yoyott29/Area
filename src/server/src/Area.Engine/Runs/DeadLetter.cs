using System.Text.Json;
using Area.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Area.Engine.Runs;

public static class DeadLetter
{
    /// <summary>
    /// Puts a dead-lettered run back in the queue as the same run, so every reaction it reaches keeps
    /// the idempotency key "{run_id}:{node_id}" it would have had. Its steps that did not succeed are
    /// removed: the worker counts attempts from them, and the replay gets the whole retry budget again.
    /// <para>
    /// The run takes <paramref name="definition"/>, the automation's workflow now: the cause the user removed may be in the workflow itself.
    /// </para>
    /// <para>
    /// A failed run (a permanent error, a revoked token for example) is replayed the same way once the
    /// user removed the cause. Steps that succeeded are kept, so the replay starts at the step that failed
    /// and never repeats an effect that was recorded.
    /// </para>
    /// <para>
    /// Returns false, and changes nothing, when the run is neither dead_letter nor failed: a run in any other
    /// status is either still handled by the worker or done, and a second replay of the same run lands here.
    /// </para>
    /// </summary>
    public static async Task<bool> ReplayAsync(AreaDb db, Guid runId, JsonElement definition, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Compare-and-set on the status: of two replays sent together, the second updates nothing.
        var replayed = await db.Runs
            .Where(r => r.Id == runId && (r.Status == "dead_letter" || r.Status == "failed"))
            .ExecuteUpdateAsync(set => set
                .SetProperty(r => r.Status, "queued")
                .SetProperty(r => r.DefinitionSnapshot, definition)
                .SetProperty(r => r.NextAttemptAt, now)
                .SetProperty(r => r.ErrorCode, (string?)null)
                .SetProperty(r => r.FinishedAt, (DateTimeOffset?)null), ct);
        if (replayed == 0)
        {
            return false;
        }

        await db.RunSteps
            .Where(s => s.RunId == runId && s.Status != "succeeded")
            .ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
