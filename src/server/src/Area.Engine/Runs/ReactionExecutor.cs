using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Core.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Engine.Runs;

/// <summary>
/// Runs what follows the trigger for one event: the steps in order, then the condition, then the
/// branch it picked. Every node that runs gets one run_step, written as soon as it finishes.
/// <para>
/// The walk stops at the first node that fails, since the nodes after it may read its output. A
/// transient error gets another attempt later, with the delays of <see cref="RetryOptions"/>, and the
/// run is dead-lettered once its last attempt failed; a permanent error fails the run at once. When the
/// run is taken again, the steps that already succeeded are skipped and their recorded outputs reused:
/// a reaction whose effect was recorded is never executed a second time.
/// </para>
/// </summary>
public sealed class ReactionExecutor(INodeRegistry registry, IServiceScopeFactory scopes, TimeProvider clock, EngineOptions options, ILogger logger)
{
    /// <param name="triggerId">The trigger's node id: {{ trigger_id.key }} reads the event's output.</param>
    /// <param name="triggerOutput">The output of the event the run acts on.</param>
    /// <param name="resume">What earlier attempts of this run already did; null on the first one.</param>
    public async Task<RunOutcome> RunAsync(
        IClaimedRun claimed, string triggerId, ReactionPlan plan, JsonElement triggerOutput, ResumeState? resume, CancellationToken ct)
    {
        var outputs = new Dictionary<string, JsonElement> { [triggerId] = triggerOutput };
        if (await RunListAsync(claimed, plan.Steps, outputs, resume, ct) is { } stopped)
        {
            return stopped;
        }

        if (plan.Condition is not { } condition)
        {
            return RunOutcome.Succeeded;
        }

        // Evaluated again on a retry: it reads the same recorded outputs, so it picks the same branch.
        var (step, result) = Evaluate(condition, outputs);
        await RecordAsync(claimed, step, ct);
        if (result is not { } taken)
        {
            return new RunOutcome("failed", step.Failure!.Code, null);
        }

        logger.LogDebug("Run {RunId}: condition {NodeId} is {Result}.", claimed.Run.RunId, condition.Id, taken);

        // An empty branch is allowed: the run simply ends.
        return await RunListAsync(claimed, taken ? plan.Then : plan.Else, outputs, resume, ct) ?? RunOutcome.Succeeded;
    }

    // Null when every reaction of the list succeeded, else how the run stops.
    private async Task<RunOutcome?> RunListAsync(
        IClaimedRun claimed,
        IReadOnlyList<ReactionNode> reactions,
        Dictionary<string, JsonElement> outputs,
        ResumeState? resume,
        CancellationToken ct)
    {
        foreach (var reaction in reactions)
        {
            if (resume is not null && resume.Succeeded.TryGetValue(reaction.Id, out var done))
            {
                outputs[reaction.Id] = done;
                continue;
            }

            var attempt = (resume?.Attempts.GetValueOrDefault(reaction.Id) ?? 0) + 1;
            var step = await ExecuteAsync(claimed.Run, reaction, outputs, attempt, ct);
            await RecordAsync(claimed, step, ct);
            if (step.Failure is { } failure)
            {
                return Decide(claimed.Run, reaction, failure, attempt);
            }

            outputs[reaction.Id] = step.Output!.Value;
        }

        return null;
    }

    private RunOutcome Decide(QueuedRun run, ReactionNode reaction, Failure failure, int attempt)
    {
        var decision = RetryPolicy.Decide(failure, attempt, clock.GetUtcNow(), options.Retry.For(run.RetryMaxAttempts), Random.Shared.NextDouble() * 2 - 1);
        var outcome = decision.RetryAt is { } at
            ? new RunOutcome("waiting_retry", failure.Code, at)
            : new RunOutcome(failure.Permanent ? "failed" : "dead_letter", failure.Code, null);
        logger.LogWarning(
            "Run {RunId}: reaction {NodeId} failed ({Code}) on attempt {Attempt}, run {Outcome}.",
            run.RunId, reaction.Id, failure.Code, attempt,
            outcome.RetryAt is { } retryAt ? $"retried at {retryAt:O}" : outcome.Status);
        return outcome;
    }

    /// <summary>
    /// The condition's step: its input is what was compared, its output the result and the branch.
    /// A left reference that cannot be resolved, or types the operator cannot compare, fail the step
    /// permanently and neither branch runs.
    /// </summary>
    private (ReactionStep Step, bool? Result) Evaluate(Condition condition, IReadOnlyDictionary<string, JsonElement> outputs)
    {
        var startedAt = clock.GetUtcNow();
        var input = new JsonObject
        {
            ["left"] = condition.Left,
            ["operator"] = condition.Operator,
            ["right"] = condition.Right is { } right ? JsonNode.Parse(right.GetRawText()) : null,
        };

        try
        {
            var left = References.ResolveSingle(condition.Left, outputs);
            input["left"] = JsonNode.Parse(left.GetRawText());
            var result = condition.Test(left);
            var output = new JsonObject { ["result"] = result, ["branch"] = result ? "then" : "else" };
            return (Step(condition, input, output, null, startedAt), result);
        }
        catch (PermanentNodeException exception)
        {
            var failure = RetryPolicy.Classify(exception);
            return (Step(condition, input, null, failure, startedAt), null);
        }
    }

    private static ReactionStep Step(Condition condition, JsonObject input, JsonObject? output, Failure? failure, DateTimeOffset startedAt) =>
        new(
            condition.Id,
            Condition.NodeType,
            1,
            JsonSerializer.SerializeToElement(input),
            output is null ? null : JsonSerializer.SerializeToElement(output),
            failure,
            startedAt);

    private async Task<ReactionStep> ExecuteAsync(
        QueuedRun run, ReactionNode reaction, Dictionary<string, JsonElement> outputs, int attempt, CancellationToken ct)
    {
        var startedAt = clock.GetUtcNow();
        JsonElement? input = null;
        try
        {
            input = References.Resolve(reaction.Parameters, outputs);
            if (registry.Find(reaction.Type) is not IReactionNode node)
            {
                throw new PermanentNodeException("unknown_reaction", $"No reaction '{reaction.Type}' is registered on this server.");
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.NodeTimeoutSeconds), clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            // Exactly the key of the step's run_steps row: one row and one key per (run, node).
            var key = $"{run.RunId}:{reaction.Id}";
            var connection = new StoredConnection(scopes, run.UserId, node.ServiceId);
            var context = new ReactionContext(run.UserId, key, input.Value, connection);
            var output = await node.ExecuteAsync(context, linked.Token);
            return new ReactionStep(reaction.Id, reaction.Type, attempt, input, JsonSerializer.SerializeToElement(output), null, startedAt);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            var failure = exception is OperationCanceledException
                ? new Failure("timeout", $"The reaction did not answer within {options.NodeTimeoutSeconds} s.", Permanent: false)
                : RetryPolicy.Classify(exception);
            logger.LogWarning(exception, "Run {RunId}: reaction {NodeId} failed ({Code}).", run.RunId, reaction.Id, failure.Code);
            return new ReactionStep(reaction.Id, reaction.Type, attempt, input, null, failure, startedAt);
        }
    }

    private Task RecordAsync(IClaimedRun claimed, ReactionStep step, CancellationToken ct) =>
        claimed.RecordReactionAsync(step, clock.GetUtcNow(), ct);
}
