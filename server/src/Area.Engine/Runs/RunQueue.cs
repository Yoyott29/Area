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

            var queued = new QueuedRun(run.Id, run.AreaId, area.UserId, run.DefinitionSnapshot, Cursor(area.TriggerState), attempts);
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
        public QueuedRun Run => queued;

        public async Task<IReadOnlyList<string>> SucceedAsync(
            PollStep step,
            IReadOnlyList<PolledEvent> events,
            JsonElement? nextCursor,
            DateTimeOffset now,
            CancellationToken ct)
        {
            var fresh = new List<string>();
            foreach (var polled in events)
            {
                // The primary key (area_id, event_key) decides what is new: a key this run, an earlier
                // run or a concurrent one already inserted inserts nothing here.
                var inserted = await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO seen_events (area_id, event_key) VALUES ({run.AreaId}, {polled.Key}) ON CONFLICT DO NOTHING",
                    ct);
                if (inserted == 1)
                {
                    fresh.Add(polled.Key);
                }
            }

            await WriteStepAsync(step, "succeeded", StepOutput(events, fresh), failure: null, now, ct);

            // A null cursor means the trigger has nothing to remember: keep the last one rather than
            // forget where an incremental trigger stopped.
            if (nextCursor is { } cursor)
            {
                area.TriggerState = cursor;
            }

            run.Status = "succeeded";
            run.NextAttemptAt = null;
            run.ErrorCode = null;
            run.FinishedAt = now;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return fresh;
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

        private static JsonElement StepOutput(IReadOnlyList<PolledEvent> events, List<string> fresh)
        {
            var list = new JsonArray();
            foreach (var polled in events)
            {
                list.Add(new JsonObject
                {
                    ["key"] = polled.Key,
                    ["new"] = fresh.Contains(polled.Key),
                    ["output"] = JsonNode.Parse(polled.Output.GetRawText()),
                });
            }

            return JsonSerializer.SerializeToElement(new JsonObject { ["events"] = list });
        }
    }
}
