using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Area.Core.Workflows;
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

        // Read before the poll: a workflow whose nodes or edges break the published format fails
        // this run permanently (invalid_definition) without consuming events it would never act on.
        // No step to blame, like a missing trigger. A trigger-only definition reads as an empty
        // graph and polls exactly as before.
        WorkflowGraph? graph = null;
        List<PolledEvent> events;
        JsonElement? nextCursor;
        try
        {
            graph = WorkflowGraph.From(run.Definition);
            (events, nextCursor) = await PollAsync(run, node, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            var failure = exception is OperationCanceledException
                ? Failure.Timeout(TimeSpan.FromSeconds(options.Value.NodeTimeoutSeconds))
                : RetryPolicy.Classify(exception);
            var now = clock.GetUtcNow();
            var decision = RetryPolicy.Decide(failure, run.Attempts + 1, now, options.Value.Retry, Random.Shared.NextDouble() * 2 - 1);

            await claimed.FailAsync(graph is null ? null : step, decision, failure.Message, now, ct);
            logger.LogWarning(
                exception,
                "Run {RunId} of area {AreaId}: poll failed ({Code}), {Outcome}.",
                run.RunId,
                run.AreaId,
                decision.ErrorCode,
                decision.RetryAt is { } at ? $"next attempt at {at:O}" : "dead-lettered");

            if (decision.DeadLetter && WorkflowDefinition.Settings(run.Definition).NotifyOnFailure)
            {
                var blamed = new FailedStep(node?.Id ?? "trigger", node?.Type ?? "unknown", failure.Code, failure.Message);
                await NotifyAsync(scope, claimed, run, [blamed], ct);
            }
            return true;
        }

        // Outside the try on purpose: a database error while recording is not the trigger's
        // failure. It reaches the loop, the transaction rolls back and the run is taken again.
        var acted = await claimed.SucceedAsync(step!, events, nextCursor, continues: !graph!.IsEmpty, clock.GetUtcNow(), ct);

        logger.Log(
            acted.Count > 0 ? LogLevel.Information : LogLevel.Debug,
            "Run {RunId} of area {AreaId}: {Acted} event(s) acted on out of {Polled} polled.",
            run.RunId,
            run.AreaId,
            acted.Count,
            events.Count);

        // A run acts on ONE event: the first the area had never seen, in the order the trigger returned
        // them, which the queue picked and returned. run_steps holds one row per (run, node) and the
        // idempotency key is exactly "{run_id}:{node_id}", so a second event in the same run would have
        // to reuse the first one's rows and keys, and a reaction that deduplicates on its key would
        // drop it. The other unseen events are not marked seen and the cursor stays where it was: the
        // trigger reports them again and a later tick's run acts on each, one per run.
        //
        // The run is already committed as running; each later step is saved as it finishes, and
        // FinishRunAsync ends the run succeeded or failed from what its steps say.
        var first = events.FirstOrDefault(e => acted.Contains(e.Key));
        if (graph.IsEmpty || first is null)
        {
            return true;
        }

        var executor = new GraphExecutor(registry, scopes, clock, options.Value, logger);
        GraphOutcome outcome;
        try
        {
            outcome = await executor.RunAsync(claimed, graph, first, ct);
        }
        catch (Exception)
        {
            // Stopped mid-run (shutdown, database error): close the run rather than leave it running.
            // A step cut short is marked unknown, since its effect may or may not have happened.
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await claimed.FinishRunAsync(executor.Branch, clock.GetUtcNow(), grace.Token);
            }
            catch (Exception finishing)
            {
                logger.LogWarning(finishing, "Run {RunId}: could not close the interrupted run.", run.RunId);
            }
            throw;
        }

        var failed = await claimed.FinishRunAsync(outcome.Branch, clock.GetUtcNow(), ct);
        if (failed && graph.Settings.NotifyOnFailure)
        {
            await NotifyAsync(scope, claimed, run, outcome.Failed, ct);
        }

        return true;
    }

    // settings.notifyOnFailure. The notifier never throws; it is absent when the engine is built by hand (tests).
    private static async Task NotifyAsync(AsyncServiceScope scope, IClaimedRun claimed, QueuedRun run, IReadOnlyList<FailedStep> failed, CancellationToken ct)
    {
        if (scope.ServiceProvider.GetService<FailureNotifier>() is { } notifier)
        {
            await notifier.NotifyAsync(claimed, run, failed, ct);
        }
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

        var connection = StoredConnection.For(scopes, registry, run.UserId, trigger.ServiceId);
        var context = new TriggerContext(run.AreaId, run.UserId, node.Parameters, run.Cursor, connection) { Manual = run.Manual };
        var result = await trigger.PollAsync(context, linked.Token);

        var events = result.Events
            .Select(e => new PolledEvent(e.Key, JsonSerializer.SerializeToElement(e.Output, e.Output.GetType(), NodeJson.Options)))
            .ToList();
        return (events, result.NextCursor);
    }
}
