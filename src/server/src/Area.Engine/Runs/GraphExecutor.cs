using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.Logic;
using Area.Core.Registry;
using Area.Core.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Engine.Runs;

/// <summary>What the nodes after the trigger did: the branch of the first condition evaluated and the failed steps.</summary>
public sealed record GraphOutcome(string? Branch, IReadOnlyList<FailedStep> Failed);

/// <summary>
/// Runs what follows the trigger for one event, over the graph of <see cref="WorkflowGraph"/>: nodes
/// in topological order, a node runs when at least one incoming edge is active. An edge is active
/// when its source succeeded and, out of a condition, when its branch is the condition's result
/// (v1 list edges also after a failed source). Skipped nodes leave no step. Every node that runs
/// gets one run_step, written as soon as it finishes; a reaction is marked running before it starts.
/// </summary>
public sealed class GraphExecutor(INodeRegistry registry, IServiceScopeFactory scopes, TimeProvider clock, EngineOptions options, ILogger logger)
{
    /// <summary>Wait before the second attempt of settings.retryOnFailure.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(3);

    // Failures a second attempt cannot fix: the definition or the data is wrong, not the service.
    private static readonly HashSet<string> NotRetried =
        [ValidationCodes.InvalidParams, "invalid_reference", "unknown_reaction", "invalid_definition", "code_error"];

    // Parameters a node reads raw: core.code reads the outputs itself, and text pasted into its code
    // (an issue title with quotes) must never become code.
    private static readonly Dictionary<string, string[]> RawParameters = new() { ["core.code"] = ["code"] };

    private enum NodeState { NotRun, Succeeded, Failed }

    /// <summary>The branch of the first condition evaluated so far (also after an interruption).</summary>
    public string? Branch { get; private set; }

    public async Task<GraphOutcome> RunAsync(IClaimedRun claimed, WorkflowGraph graph, PolledEvent polled, CancellationToken ct)
    {
        var count = graph.Nodes.Count;
        var state = new NodeState[count];
        var taken = new string?[count];

        // What flows along an edge, read as $input by the child: a node's output, or for a condition
        // the data that reached it (it only routes).
        var flow = new JsonElement?[count];
        var outputs = new Dictionary<string, JsonElement> { [graph.Trigger.Id] = polled.Output };
        state[graph.Trigger.Index] = NodeState.Succeeded;
        flow[graph.Trigger.Index] = polled.Output;
        var failed = new List<FailedStep>();

        foreach (var index in graph.Order)
        {
            var active = graph.Incoming(index).Where(e => IsActive(e, state, taken)).ToList();
            if (active.Count == 0)
            {
                continue;
            }

            var node = graph.Nodes[index];
            var input = Merge(active.Select(e => e.From).Distinct().Select(from => flow[from]));
            var context = new Dictionary<string, JsonElement>(outputs) { [JsSandbox.InputKey] = input };

            ReactionStep step;
            if (node.IsCondition)
            {
                (step, var result) = Evaluate(node, context, ct);
                if (result is { } value)
                {
                    taken[index] = value ? "then" : "else";
                    Branch ??= taken[index];
                    flow[index] = input;
                    logger.LogDebug("Run {RunId}: condition {NodeId} is {Result}.", claimed.Run.RunId, node.Id, value);
                }
            }
            else
            {
                step = await ExecuteAsync(claimed, graph.Settings, node, context, ct);
                flow[index] = step.Output;
            }

            if (step.Failure is { } failure)
            {
                state[index] = NodeState.Failed;
                failed.Add(new FailedStep(node.Id, node.Type, failure.Code, failure.Message));
            }
            else
            {
                state[index] = NodeState.Succeeded;
                outputs[node.Id] = step.Output!.Value;
            }

            await claimed.RecordReactionAsync(step, clock.GetUtcNow(), ct);
        }

        return new GraphOutcome(Branch, failed);
    }

    private static bool IsActive(GraphEdge edge, NodeState[] state, string?[] taken) => state[edge.From] switch
    {
        NodeState.NotRun => false,
        NodeState.Succeeded => edge.Branch is null || taken[edge.From] == edge.Branch,
        NodeState.Failed => edge.Always && edge.Branch is null,
        _ => false,
    };

    /// <summary>One parent: its data as is. Several: their objects merged, later parents winning on a shared key.</summary>
    private static JsonElement Merge(IEnumerable<JsonElement?> parents)
    {
        var given = parents.OfType<JsonElement>().ToList();
        if (given.Count == 1)
        {
            return given[0];
        }

        var merged = new JsonObject();
        foreach (var parent in given.Where(p => p.ValueKind == JsonValueKind.Object))
        {
            foreach (var property in parent.EnumerateObject())
            {
                merged[property.Name] = JsonNode.Parse(property.Value.GetRawText());
            }
        }
        return JsonSerializer.SerializeToElement(merged);
    }

    /// <summary>
    /// The condition's step: its input is what was compared, its output the result and the branch.
    /// A reference that cannot be resolved, types the operator cannot compare or a failing expression
    /// fail the step permanently and neither branch runs.
    /// </summary>
    private (ReactionStep Step, bool? Result) Evaluate(GraphNode node, IReadOnlyDictionary<string, JsonElement> outputs, CancellationToken ct)
    {
        var startedAt = clock.GetUtcNow();
        var input = new JsonObject();
        try
        {
            var condition = Condition.From(node.Id, node.Parameters);
            var result = condition.Evaluate(outputs, input, ct);
            var output = new JsonObject { ["result"] = result, ["branch"] = result ? "then" : "else" };
            return (ConditionStep(node, input, output, null, startedAt), result);
        }
        catch (PermanentNodeException exception)
        {
            return (ConditionStep(node, input, null, RetryPolicy.Classify(exception), startedAt), null);
        }
    }

    private static ReactionStep ConditionStep(GraphNode node, JsonObject input, JsonObject? output, Failure? failure, DateTimeOffset startedAt) =>
        new(
            node.Id,
            Condition.NodeType,
            1,
            JsonSerializer.SerializeToElement(input),
            output is null ? null : JsonSerializer.SerializeToElement(output),
            failure,
            startedAt);

    private async Task<ReactionStep> ExecuteAsync(
        IClaimedRun claimed,
        WorkflowSettings settings,
        GraphNode node,
        IReadOnlyDictionary<string, JsonElement> outputs,
        CancellationToken ct)
    {
        var run = claimed.Run;
        var startedAt = clock.GetUtcNow();
        JsonElement input;
        IReactionNode reaction;
        try
        {
            reaction = registry.Find(node.Type) as IReactionNode
                ?? throw new PermanentNodeException("unknown_reaction", $"No reaction '{node.Type}' is registered on this server.");
            input = Resolve(node, reaction, outputs);
        }
        catch (PermanentNodeException exception)
        {
            logger.LogWarning("Run {RunId}: reaction {NodeId} could not start ({Code}): {Message}", run.RunId, node.Id, exception.Code, exception.Message);
            return new ReactionStep(node.Id, node.Type, 1, null, null, RetryPolicy.Classify(exception), startedAt);
        }

        await claimed.StartStepAsync(node.Id, node.Type, input, startedAt, ct);

        var attempts = 1;
        var (output, failure) = await AttemptAsync(run, node, reaction, input, outputs, ct);
        if (failure is not null && settings.RetryOnFailure && !NotRetried.Contains(failure.Code))
        {
            // One more try, the same step and idempotency key; a Retry-After up to 10 s is honoured.
            var wait = failure.RetryAfter is { } after && after > RetryDelay ? TimeSpan.FromTicks(Math.Min(after.Ticks, TimeSpan.FromSeconds(10).Ticks)) : RetryDelay;
            logger.LogInformation("Run {RunId}: reaction {NodeId} failed ({Code}), retrying in {Wait}.", run.RunId, node.Id, failure.Code, wait);
            await Task.Delay(wait, clock, ct);
            attempts = 2;
            (output, failure) = await AttemptAsync(run, node, reaction, input, outputs, ct);
        }

        return new ReactionStep(node.Id, node.Type, attempts, input, output, failure, startedAt);
    }

    private async Task<(JsonElement? Output, Failure? Failure)> AttemptAsync(
        QueuedRun run,
        GraphNode node,
        IReactionNode reaction,
        JsonElement input,
        IReadOnlyDictionary<string, JsonElement> outputs,
        CancellationToken ct)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.NodeTimeoutSeconds), clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            // Exactly the key of the step's run_steps row: one row and one key per (run, node).
            var key = $"{run.RunId}:{node.Id}";
            var connection = StoredConnection.For(scopes, registry, run.UserId, reaction.ServiceId);
            var context = new ReactionContext(run.UserId, key, input, connection) { Outputs = outputs, AreaId = run.AreaId };
            var output = await reaction.ExecuteAsync(context, linked.Token);
            return (JsonSerializer.SerializeToElement(output), null);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            var failure = exception is OperationCanceledException
                ? new Failure("timeout", $"The reaction did not answer within {options.NodeTimeoutSeconds} s.", Permanent: false)
                : RetryPolicy.Classify(exception);
            logger.LogWarning(exception, "Run {RunId}: reaction {NodeId} failed ({Code}).", run.RunId, node.Id, failure.Code);
            return (null, failure);
        }
    }

    /// <summary>The parameters after {{ }} resolution, fitted to the types the node declares.</summary>
    private static JsonElement Resolve(GraphNode node, IReactionNode reaction, IReadOnlyDictionary<string, JsonElement> outputs)
    {
        JsonElement resolved;
        if (RawParameters.TryGetValue(node.Type, out var rawKeys) && node.Parameters.ValueKind == JsonValueKind.Object)
        {
            var parameters = JsonNode.Parse(node.Parameters.GetRawText())!.AsObject();
            var kept = rawKeys.Where(parameters.ContainsKey).ToDictionary(k => k, k => parameters[k]?.DeepClone());
            foreach (var key in kept.Keys)
            {
                parameters.Remove(key);
            }
            var partial = JsonNode.Parse(References.Resolve(JsonSerializer.SerializeToElement(parameters), outputs).GetRawText())!.AsObject();
            foreach (var (key, value) in kept)
            {
                partial[key] = value;
            }
            resolved = JsonSerializer.SerializeToElement(partial);
        }
        else
        {
            resolved = References.Resolve(node.Parameters, outputs);
        }

        return ParameterCoercion.Apply(resolved, node.Parameters, reaction.ParametersType);
    }
}
