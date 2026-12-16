using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Area.Engine.Runs;

public sealed class RunQueue(AreaDb db) : IRunQueue
{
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
                    WHERE status IN ('queued', 'waiting_retry') AND next_attempt_at <= {now}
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
            var attempts = await db.RunSteps.Where(s => s.RunId == run.Id).MaxAsync(s => (int?)s.Attempts, ct) ?? 0;

            var queued = new QueuedRun(run.Id, run.AreaId, area.UserId, run.DefinitionSnapshot, Cursor(area.TriggerState), attempts)
            {
                Manual = ManualRun.Is(run.EventKey),
                AreaName = area.Name,
            };
            return new ClaimedRun(db, transaction, run, area, queued);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    // trigger_state defaults to '{}', which stands for "never polled": the trigger then gets no cursor.
    private static JsonElement? Cursor(JsonElement state) =>
        state.ValueKind == JsonValueKind.Object && !state.EnumerateObject().Any() ? null : state;

    private sealed class ClaimedRun(AreaDb db, IDbContextTransaction transaction, Run run, AreaRow area, QueuedRun queued)
        : IClaimedRun
    {
        private const string NoEvent = "no_event";

        private const string NoEventMessage =
            "The trigger has nothing to replay yet: it returned no event. Create one at the source (a new issue, message, item...) or wait for the next one, then run the workflow again.";

        public QueuedRun Run => queued;

        public async Task<IReadOnlyList<string>> SucceedAsync(
            PollStep step,
            IReadOnlyList<PolledEvent> events,
            JsonElement? nextCursor,
            bool continues,
            DateTimeOffset now,
            CancellationToken ct)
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

            // A manual run replays the latest event when nothing is new. It is already in seen_events
            // (that is why nothing was inserted), so the key stays unique and is not written again.
            if (acted is null && queued.Manual && events.Count > 0)
            {
                acted = events[0].Key;
            }

            // An unseen event besides the acted one: the cursor must not move past it.
            var leftOver = unseen.Count > 1;
            if (!leftOver && nextCursor is { } cursor)
            {
                // A null cursor means the trigger has nothing to remember: keep the last one rather
                // than forget where an incremental trigger stopped.
                area.TriggerState = cursor;
            }

            // A poll that found nothing to act on leaves no run. A manual run stays: its 202 named
            // the run and the user is waiting for it in the history. The steps of an earlier failed
            // attempt go with the row (ON DELETE CASCADE), and the trigger step is not worth writing.
            if (acted is null && !queued.Manual)
            {
                db.Runs.Remove(run);
            }
            else if (acted is null && events.Count == 0)
            {
                // A manual run with nothing to act on: say why, instead of a silent success.
                await WriteStepAsync(step, "failed", StepOutput(events, unseen, acted), (NoEvent, NoEventMessage), now, ct);
                run.Status = "failed";
                run.NextAttemptAt = null;
                run.ErrorCode = NoEvent;
                run.FinishedAt = now;
            }
            else
            {
                await WriteStepAsync(step, "succeeded", StepOutput(events, unseen, acted), failure: null, now, ct);
                var output = events.FirstOrDefault(e => e.Key == acted)?.Output;
                if (output is { ValueKind: JsonValueKind.Object } eventOutput)
                {
                    run.TriggerOutput = eventOutput;
                }
                var running = continues && acted is not null;
                run.Status = running ? "running" : "succeeded";
                run.NextAttemptAt = null;
                run.ErrorCode = null;
                run.FinishedAt = running ? null : now;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return acted is null ? [] : [acted];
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

        public async Task StartStepAsync(string nodeId, string nodeType, JsonElement? input, DateTimeOffset startedAt, CancellationToken ct)
        {
            var row = await RowAsync(nodeId, nodeType, startedAt, ct);
            row.Status = "running";
            row.Attempts = 1;
            row.Input = input;

            // The run's transaction is committed by now: this save is a transaction of its own.
            await db.SaveChangesAsync(ct);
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

            // The run's transaction is committed by now: this save is a transaction of its own.
            await db.SaveChangesAsync(ct);
        }

        public async Task<bool> FinishRunAsync(string? branch, DateTimeOffset now, CancellationToken ct)
        {
            // A step still running here was cut short (the engine stopped mid-run): its effect may or
            // may not have happened, which is what 'unknown' says. It fails the run.
            var stuck = await db.RunSteps.Where(s => s.RunId == run.Id && s.Status == "running").ToListAsync(ct);
            foreach (var step in stuck)
            {
                step.Status = "unknown";
                step.ErrorCode ??= "interrupted";
                step.ErrorMessage ??= "The engine stopped while this step was running: its effect may or may not have happened.";
                step.FinishedAt = now;
            }

            // Read from the table, not from what this instance recorded: the steps are the truth the
            // history shows. The anonymous row tells "no failed step" from "failed without a code".
            var failed = await db.RunSteps
                .AsNoTracking()
                .Where(s => s.RunId == run.Id && s.Status == "failed")
                .OrderBy(s => s.StartedAt)
                .ThenBy(s => s.Id)
                .Select(s => new { s.ErrorCode })
                .FirstOrDefaultAsync(ct);

            var isFailed = failed is not null || stuck.Count > 0;
            run.Status = isFailed ? "failed" : "succeeded";
            run.ErrorCode = failed is not null ? failed.ErrorCode : stuck.Count > 0 ? "interrupted" : null;
            run.Branch = branch is "then" or "else" ? branch : null;
            run.FinishedAt = now;

            // The run's transaction is committed by now: this save is a transaction of its own.
            await db.SaveChangesAsync(ct);
            return isFailed;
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
