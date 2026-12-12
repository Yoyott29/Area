using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Area.Engine.Runs;

/// <summary>
/// Takes the runs the hook scheduler queued, one at a time, and polls the area's trigger. What
/// the trigger returns is recorded once, whatever the number of runs or replicas that see it.
/// </summary>
public sealed class RunWorker(
    IServiceScopeFactory scopes,
    INodeRegistry registry,
    TimeProvider clock,
    IOptions<EngineOptions> options,
    ILogger<RunWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        EngineLoop.RunAsync(
            nameof(RunWorker),
            PassAsync,
            TimeSpan.FromSeconds(options.Value.WorkerTickSeconds),
            clock,
            logger,
            stoppingToken);

    /// <summary>Runs the oldest due run. Returns false when none was due.</summary>
    public async Task<bool> PassAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IRunQueue>();
        await using var claimed = await queue.TakeNextAsync(clock.GetUtcNow(), ct);
        if (claimed is null)
        {
            return false;
        }

        var run = claimed.Run;
        var node = TriggerNode.From(run.Definition);
        var step = node is null ? null : new PollStep(node.Id, node.Type, node.Parameters, run.Attempts + 1);

        // Read before the poll: a workflow whose steps, condition or branches break the published
        // format fails this run permanently (invalid_definition) without consuming events it would
        // never act on. No step to blame, like a missing trigger. A trigger-only definition reads
        // as an empty plan and polls exactly as before.
        ReactionPlan? plan = null;
        List<PolledEvent> events;
        JsonElement? nextCursor;
        try
        {
            plan = ReactionPlan.From(run.Definition);
            (events, nextCursor) = await PollAsync(run, node, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            var failure = exception is OperationCanceledException
                ? Failure.Timeout(TimeSpan.FromSeconds(options.Value.NodeTimeoutSeconds))
                : RetryPolicy.Classify(exception);
            var now = clock.GetUtcNow();
            var decision = RetryPolicy.Decide(failure, run.Attempts + 1, now, options.Value.Retry, Random.Shared.NextDouble() * 2 - 1);

            await claimed.FailAsync(plan is null ? null : step, decision, failure.Message, now, ct);
            logger.LogWarning(
                exception,
                "Run {RunId} of area {AreaId}: poll failed ({Code}), {Outcome}.",
                run.RunId,
                run.AreaId,
                decision.ErrorCode,
                decision.RetryAt is { } at ? $"next attempt at {at:O}" : "dead-lettered");
            return true;
        }

        // Outside the try on purpose: a database error while recording is not the trigger's
        // failure. It reaches the loop, the transaction rolls back and the run is taken again.
        var fresh = await claimed.SucceedAsync(step!, events, nextCursor, clock.GetUtcNow(), ct);

        logger.Log(
            fresh.Count > 0 ? LogLevel.Information : LogLevel.Debug,
            "Run {RunId} of area {AreaId}: {New} new event(s) out of {Polled}.",
            run.RunId,
            run.AreaId,
            fresh.Count,
            events.Count);

        // The keys in `fresh` are the events this area had never seen: only they reach the reactions.
        // The run is already committed as succeeded; each later step is saved as it finishes.
        //
        // A run acts on ONE event: the first new one, in the order the trigger returned them.
        // run_steps holds one row per (run, node) and the idempotency key is exactly
        // "{run_id}:{node_id}", so a second event in the same run would have to reuse the first one's
        // rows and keys, and a reaction that deduplicates on its key would drop it. The other new
        // events are still marked seen (the trigger step lists them with "new": true) but get no
        // reactions; the warning below says how many. Acting on each needs one run per event.
        var first = events.FirstOrDefault(e => fresh.Contains(e.Key));
        if (!plan.IsEmpty && first is not null)
        {
            if (fresh.Count > 1)
            {
                logger.LogWarning(
                    "Run {RunId} of area {AreaId}: {New} new events, reactions run for {Key} only; {Skipped} skipped.",
                    run.RunId,
                    run.AreaId,
                    fresh.Count,
                    first.Key,
                    fresh.Count - 1);
            }

            var executor = new ReactionExecutor(registry, clock, options.Value, logger);
            await executor.RunAsync(claimed, node!.Id, plan, first, ct);
        }

        return true;
    }

    private async Task<(List<PolledEvent> Events, JsonElement? NextCursor)> PollAsync(QueuedRun run, TriggerNode? node, CancellationToken ct)
    {
        if (node is null)
        {
            throw new PermanentNodeException("invalid_definition", "The workflow has no trigger with an id and a type.");
        }

        if (registry.Find(node.Type) is not ITriggerNode trigger)
        {
            throw new PermanentNodeException("unknown_trigger", $"No action '{node.Type}' is registered on this server.");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.NodeTimeoutSeconds), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

        var context = new TriggerContext(run.AreaId, run.UserId, node.Parameters, run.Cursor, NoConnection.Instance);
        var result = await trigger.PollAsync(context, linked.Token);

        var events = result.Events
            .Select(e => new PolledEvent(e.Key, JsonSerializer.SerializeToElement(e.Output, e.Output.GetType(), NodeJson.Options)))
            .ToList();
        return (events, result.NextCursor);
    }
}
