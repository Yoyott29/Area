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
        if (run.Resume is { } resume)
        {
            await ResumeAsync(claimed, resume, ct);
            return true;
        }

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
            var decision = RetryPolicy.Decide(failure, run.Attempts + 1, now, options.Value.Retry.For(run.RetryMaxAttempts), Random.Shared.NextDouble() * 2 - 1);

            await claimed.FailAsync(plan is null ? null : step, decision, failure.Message, now, ct);
            logger.LogWarning(
                exception,
                "Run {RunId} of area {AreaId}: poll failed ({Code}), {Outcome}.",
                run.RunId,
                run.AreaId,
                decision.ErrorCode,
                decision.RetryAt is { } at ? $"next attempt at {at:O}" : "dead-lettered");
            if (decision.DeadLetter)
            {
                await WarnAsync(run, decision.ErrorCode, ct);
            }

            return true;
        }

        // Outside the try on purpose: a database error while recording is not the trigger's
        // failure. It reaches the loop, the transaction rolls back and the run is taken again.
        var acted = await claimed.SucceedAsync(step!, events, nextCursor, clock.GetUtcNow(), ct, reactionsFollow: !plan.IsEmpty);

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
        // FinishRunAsync says how the run ended: succeeded, failed, waiting for a retry or dead-lettered.
        var first = events.FirstOrDefault(e => acted.Contains(e.Key));
        if (!plan.IsEmpty && first is not null)
        {
            var executor = new ReactionExecutor(registry, scopes, clock, options.Value, logger);
            var outcome = await executor.RunAsync(claimed, node!.Id, plan, first.Output, resume: null, ct);
            await FinishAsync(claimed, outcome, ct);
        }

        return true;
    }

    // A retry (or a replay) of a run whose trigger already acted: the event is the one recorded on the
    // run, never a new poll, and the steps that succeeded are skipped.
    private async Task ResumeAsync(IClaimedRun claimed, ResumeState resume, CancellationToken ct)
    {
        var run = claimed.Run;
        await claimed.ResumeAsync(clock.GetUtcNow(), ct);

        RunOutcome outcome;
        try
        {
            var plan = ReactionPlan.From(run.Definition);
            var triggerId = TriggerNode.From(run.Definition)!.Id;
            var executor = new ReactionExecutor(registry, scopes, clock, options.Value, logger);
            outcome = await executor.RunAsync(claimed, triggerId, plan, resume.TriggerOutput, resume, ct);
        }
        catch (PermanentNodeException exception)
        {
            // A replay takes the workflow as it is now, which may no longer be readable.
            outcome = new RunOutcome("failed", exception.Code, null);
        }

        await FinishAsync(claimed, outcome, ct);
        logger.LogInformation("Run {RunId} of area {AreaId} resumed: {Status}.", run.RunId, run.AreaId, outcome.Status);
    }

    private async Task FinishAsync(IClaimedRun claimed, RunOutcome outcome, CancellationToken ct)
    {
        await claimed.FinishRunAsync(outcome, clock.GetUtcNow(), ct);
        if (outcome.Status is "failed" or "dead_letter")
        {
            await WarnAsync(claimed.Run, outcome.ErrorCode, ct);
        }
    }

    // The run is over and recorded: a warning that cannot be sent is logged and changes nothing about it.
    private async Task WarnAsync(QueuedRun run, string? errorCode, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IFailureNotice>() is not { } notice)
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.NodeTimeoutSeconds), clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await notice.SendAsync(run.RunId, errorCode, linked.Token);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                exception, "Run {RunId} of area {AreaId}: the failure warning could not be sent.", run.RunId, run.AreaId);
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

        var connection = new StoredConnection(scopes, run.UserId, trigger.ServiceId);
        var context = new TriggerContext(run.AreaId, run.UserId, node.Parameters, run.Cursor, connection);
        var result = await trigger.PollAsync(context, linked.Token);

        var events = result.Events
            .Select(e => new PolledEvent(e.Key, JsonSerializer.SerializeToElement(e.Output, e.Output.GetType(), NodeJson.Options)))
            .ToList();
        return (events, result.NextCursor);
    }
}
