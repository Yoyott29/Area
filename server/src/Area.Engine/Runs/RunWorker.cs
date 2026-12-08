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

        List<PolledEvent> events;
        JsonElement? nextCursor;
        try
        {
            (events, nextCursor) = await PollAsync(run, node, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            var failure = exception is OperationCanceledException
                ? Failure.Timeout(TimeSpan.FromSeconds(options.Value.NodeTimeoutSeconds))
                : RetryPolicy.Classify(exception);
            var now = clock.GetUtcNow();
            var decision = RetryPolicy.Decide(failure, run.Attempts + 1, now, options.Value.Retry, Random.Shared.NextDouble() * 2 - 1);

            await claimed.FailAsync(step, decision, failure.Message, now, ct);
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

        // Hand-off point. Reactions are not executed by this worker: the keys in `fresh` are the
        // events this area had never seen, and they are where the reaction executor takes over.
        // Until it exists, a run ends here, succeeded, with its events recorded in its trigger step.
        logger.Log(
            fresh.Count > 0 ? LogLevel.Information : LogLevel.Debug,
            "Run {RunId} of area {AreaId}: {New} new event(s) out of {Polled}.",
            run.RunId,
            run.AreaId,
            fresh.Count,
            events.Count);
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
