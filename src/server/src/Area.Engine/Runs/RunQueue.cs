using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Area.Engine.Runs;

public sealed class RunQueue(AreaDb db) : IRunQueue
{
    /// <summary>
    /// How long a run may stay 'running' while its reactions execute. A worker that dies mid-run leaves
    /// it there; once the lease is over the queue hands it out again and the run resumes after the
    /// steps it had already recorded.
    /// </summary>
    public static readonly TimeSpan RunningLease = TimeSpan.FromMinutes(10);

    public async Task<IClaimedRun?> TakeNextAsync(DateTimeOffset now, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // The transaction stays open for the whole poll and holds the row lock. SKIP LOCKED lets
            // another worker take the next run instead of waiting, and a worker that dies rolls
            // back, which hands the run, still queued, to whoever comes next.
            var due = await db.Runs
                .FromSql($"""
                    SELECT * FROM runs
                    WHERE status IN ('queued', 'waiting_retry', 'running') AND next_attempt_at <= {now}
                    ORDER BY next_attempt_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(ct);
            if (due.Count == 0)
            {
                await transaction.DisposeAsync();
                return null;
            }

            var run = due[0];
            var area = await db.Areas.SingleAsync(a => a.Id == run.AreaId, ct);
            var steps = await db.RunSteps.AsNoTracking().Where(s => s.RunId == run.Id).ToListAsync(ct);
            var attempts = steps.Count == 0 ? 0 : steps.Max(s => s.Attempts);

            var queued = new QueuedRun(
                run.Id, run.AreaId, area.UserId, run.DefinitionSnapshot, Cursor(area.TriggerState), attempts, Resume(run, steps),
                area.RetryMaxAttempts);
            return new ClaimedRun(db, transaction, run, area, queued);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    // A run whose trigger step succeeded has acted on an event already (seen_events holds it): it goes
    // on with its reactions, skipping the steps that succeeded, instead of polling again.
    private static ResumeState? Resume(Run run, List<RunStep> steps)
    {
        var triggerId = TriggerNode.From(run.DefinitionSnapshot)?.Id;
        if (triggerId is null || !steps.Any(s => s.NodeId == triggerId && s.Status == "succeeded"))
        {
            return null;
        }

        var after = steps.Where(s => s.NodeId != triggerId).ToList();
        return new ResumeState(
            run.TriggerOutput,
            after.Where(s => s.Status == "succeeded")
                .ToDictionary(s => s.NodeId, s => s.Output ?? PollRun.NoOutput),
            after.Where(s => s.Status != "succeeded").ToDictionary(s => s.NodeId, s => s.Attempts));
    }

    // trigger_state defaults to '{}', which stands for "never polled": the trigger then gets no cursor.
    private static JsonElement? Cursor(JsonElement state) =>
        state.ValueKind == JsonValueKind.Object && !state.EnumerateObject().Any() ? null : state;

    private sealed class ClaimedRun(AreaDb db, IDbContextTransaction transaction, Run run, AreaRow area, QueuedRun queued)
        : IClaimedRun
    {
        public QueuedRun Run => queued;

        public async Task<IReadOnlyList<string>> SucceedAsync(
            PollStep step,
            IReadOnlyList<PolledEvent> events,
            JsonElement? nextCursor,
            DateTimeOffset now,
            CancellationToken ct,
            bool reactionsFollow = false)
        {
            // The first insert that lands decides which event this run acts on, and stops the walk: the
            // events after it are not inserted, so they are not seen and the trigger reports them again.
            // The primary key (area_id, event_key) is the judge: a key an earlier run, a concurrent one
            // or a replica already inserted inserts nothing here.
            string? acted = null;
            var unseen = new HashSet<string>();
            for (var i = 0; i < events.Count && acted is null; i++)
            {
                var inserted = await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO seen_events (area_id, event_key) VALUES ({run.AreaId}, {events[i].Key}) ON CONFLICT DO NOTHING",
                    ct);
                if (inserted != 1)
                {
                    continue;
                }

                acted = events[i].Key;
                unseen.Add(acted);

                // Read after the insert: a later entry carrying the acted key again is not left over.
                var later = events.Skip(i + 1).Select(e => e.Key).ToList();
                var seen = await db.SeenEvents
                    .AsNoTracking()
                    .Where(s => s.AreaId == run.AreaId && later.Contains(s.EventKey))
                    .Select(s => s.EventKey)
                    .ToListAsync(ct);
                unseen.UnionWith(later.Except(seen));
            }

            // An unseen event besides the acted one: the cursor must not move past it.
            var leftOver = unseen.Count > 1;
            if (!leftOver && nextCursor is { } cursor)
            {
                // A null cursor means the trigger has nothing to remember: keep the last one rather
                // than forget where an incremental trigger stopped.
                area.TriggerState = cursor;
            }

            // A poll that found nothing to act on leaves no run. A manual or webhook run stays: its
            // 202 named the run and the user looks for it in the history. The steps of an earlier failed
            // attempt go with the row (ON DELETE CASCADE), and the trigger step is not worth writing.
            if (acted is null && !PollRun.WasRequested(run.EventKey))
            {
                db.Runs.Remove(run);
            }
            else
            {
                await WriteStepAsync(step, "succeeded", StepOutput(events, unseen, acted), failure: null, now, ct);
                run.ErrorCode = null;
                if (acted is not null)
                {
                    // Kept on the run: a retry of its reactions reads the event from here, not from a new poll.
                    run.TriggerOutput = events.First(e => e.Key == acted).Output;
                }

                if (acted is not null && reactionsFollow)
                {
                    run.Status = "running";
                    run.NextAttemptAt = now + RunningLease;
                    run.FinishedAt = null;
                }
                else
                {
                    run.Status = "succeeded";
                    run.NextAttemptAt = null;
                    run.FinishedAt = now;
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return acted is null ? [] : [acted];
        }

        public async Task ResumeAsync(DateTimeOffset now, CancellationToken ct)
        {
            run.Status = "running";
            run.NextAttemptAt = now + RunningLease;
            run.ErrorCode = null;
            run.FinishedAt = null;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        public async Task FailAsync(PollStep? step, RetryDecision decision, string message, DateTimeOffset now, CancellationToken ct)
        {
            if (step is not null)
            {
                await WriteStepAsync(step, "failed", output: null, (decision.ErrorCode, message), now, ct);
            }

            run.ErrorCode = decision.ErrorCode;
            if (decision.RetryAt is { } retryAt)
            {
                run.Status = "waiting_retry";
                run.NextAttemptAt = retryAt;
            }
            else
            {
                run.Status = "dead_letter";
                run.NextAttemptAt = null;
                run.FinishedAt = now;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync();
            db.ChangeTracker.Clear();
        }

        private async Task WriteStepAsync(
            PollStep step,
            string status,
            JsonElement? output,
            (string Code, string Message)? failure,
            DateTimeOffset now,
            CancellationToken ct)
        {
            var row = await RowAsync(step.NodeId, step.NodeType, now, ct);
            row.Status = status;
            row.Attempts = step.Attempt;
            row.Input = step.Input;
            row.Output = output;
            row.ErrorCode = failure?.Code;
            row.ErrorMessage = failure?.Message;
            row.FinishedAt = now;
        }

        public async Task RecordReactionAsync(ReactionStep step, DateTimeOffset now, CancellationToken ct)
        {
            var row = await RowAsync(step.NodeId, step.NodeType, step.StartedAt, ct);
            row.Status = step.Failure is null ? "succeeded" : "failed";
            row.Attempts = step.Attempts;
            row.Input = step.Input;
            row.Output = step.Output;
            row.ErrorCode = step.Failure?.Code;
            row.ErrorMessage = step.Failure?.Message;
            row.FinishedAt = now;

            // The branch the condition picked, so the history can show it without reading the steps.
            if (step.NodeType == Condition.NodeType
                && step.Output is { ValueKind: JsonValueKind.Object } output
                && output.TryGetProperty("branch", out var branch))
            {
                run.Branch = branch.GetString();
            }

            // The run's transaction is committed by now: this save is a transaction of its own.
            await db.SaveChangesAsync(ct);
        }

        public async Task FinishRunAsync(RunOutcome outcome, DateTimeOffset now, CancellationToken ct)
        {
            run.Status = outcome.Status;
            run.ErrorCode = outcome.ErrorCode;
            run.NextAttemptAt = outcome.RetryAt;
            run.FinishedAt = outcome.Status == "waiting_retry" ? null : now;

            // The run's transaction is committed by now: this save is a transaction of its own.
            await db.SaveChangesAsync(ct);
        }

        private async Task<RunStep> RowAsync(string nodeId, string nodeType, DateTimeOffset startedAt, CancellationToken ct)
        {
            // (run_id, node_id) is unique: a retry updates the step of the first attempt.
            var row = await db.RunSteps.SingleOrDefaultAsync(s => s.RunId == run.Id && s.NodeId == nodeId, ct);
            if (row is null)
            {
                row = new RunStep
                {
                    RunId = run.Id,
                    NodeId = nodeId,
                    NodeType = nodeType,
                    IdempotencyKey = $"{run.Id}:{nodeId}",
                    StartedAt = startedAt,
                };
                db.RunSteps.Add(row);
            }

            return row;
        }

        // "new" is whether the area had never seen the event, so an event left for a later poll reads
        // new: true; "acted" is whether this run is the one that acts on it.
        private static JsonElement StepOutput(IReadOnlyList<PolledEvent> events, HashSet<string> unseen, string? acted)
        {
            var list = new JsonArray();
            foreach (var polled in events)
            {
                list.Add(new JsonObject
                {
                    ["key"] = polled.Key,
                    ["new"] = unseen.Contains(polled.Key),
                    ["acted"] = polled.Key == acted,
                    ["output"] = JsonNode.Parse(polled.Output.GetRawText()),
                });
            }

            return JsonSerializer.SerializeToElement(new JsonObject { ["events"] = list });
        }
    }
}
