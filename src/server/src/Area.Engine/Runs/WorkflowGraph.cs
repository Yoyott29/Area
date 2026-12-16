using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Area.Core.Workflows;

namespace Area.Engine.Runs;

/// <summary>A node of the run graph. Index is its position in <see cref="WorkflowGraph.Nodes"/>.</summary>
public sealed record GraphNode(int Index, string Id, string Type, JsonElement Parameters)
{
    public bool IsCondition => Type == Condition.NodeType;
}

/// <summary>
/// An edge of the run graph. Active when its source succeeded (and, out of a condition, when the
/// branch matches the result). <paramref name="Always"/> edges are also active after a failed source:
/// they chain the reactions of a schemaVersion 1 list, where a failure did not stop the next one.
/// </summary>
public sealed record GraphEdge(int From, int To, string? Branch, bool Always);

/// <summary>
/// The workflow as the executor runs it, whatever its schema version: schemaVersion 2 maps one to
/// one, schemaVersion 1 becomes trigger → steps → condition → then / else chains.
/// </summary>
public sealed partial class WorkflowGraph
{
    private readonly ILookup<int, GraphEdge> _incoming;

    private WorkflowGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, int trigger, WorkflowSettings settings)
    {
        Nodes = nodes;
        Edges = edges;
        Trigger = nodes[trigger];
        Settings = settings;
        _incoming = edges.ToLookup(e => e.To);
        Order = TopologicalOrder(nodes, edges, trigger);
    }

    public IReadOnlyList<GraphNode> Nodes { get; }

    public IReadOnlyList<GraphEdge> Edges { get; }

    public GraphNode Trigger { get; }

    public WorkflowSettings Settings { get; }

    /// <summary>Every node but the trigger, parents before children; ties keep the document order.</summary>
    public IReadOnlyList<int> Order { get; }

    /// <summary>True for a trigger-only workflow: the run ends with its poll.</summary>
    public bool IsEmpty => Order.Count == 0;

    public IEnumerable<GraphEdge> Incoming(int node) => _incoming[node];

    /// <summary>
    /// Reads either schema version. A definition that breaks the published shape throws a
    /// <see cref="PermanentNodeException"/> with the code invalid_definition and a message naming the part.
    /// </summary>
    public static WorkflowGraph From(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("The workflow is not a JSON object.");
        }

        var settings = WorkflowDefinition.Settings(definition);
        return WorkflowDefinition.IsGraph(definition) ? FromGraph(definition, settings) : FromLists(definition, settings);
    }

    // ---------- schemaVersion 2 ----------

    private static WorkflowGraph FromGraph(JsonElement definition, WorkflowSettings settings)
    {
        if (!definition.TryGetProperty("nodes", out var nodesElement) || nodesElement.ValueKind != JsonValueKind.Array)
        {
            throw Invalid("'nodes' must be a list of nodes.");
        }
        if (nodesElement.GetArrayLength() > WorkflowDefinition.MaxNodes)
        {
            throw Invalid($"The workflow holds more than {WorkflowDefinition.MaxNodes} nodes.");
        }

        var nodes = new List<GraphNode>();
        var byId = new Dictionary<string, int>();
        foreach (var element in nodesElement.EnumerateArray())
        {
            var node = ReadNode(element, "nodes", nodes.Count);
            if (!byId.TryAdd(node.Id, node.Index))
            {
                throw Invalid($"The node id '{node.Id}' is used twice.");
            }
            nodes.Add(node);
        }

        if (!byId.TryGetValue(WorkflowDefinition.TriggerId, out var trigger))
        {
            throw Invalid("The workflow has no node with the id 'trigger'.");
        }

        var edges = new List<GraphEdge>();
        if (definition.TryGetProperty("edges", out var edgesElement) && edgesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var edge in edgesElement.EnumerateArray())
            {
                var from = End(edge, "from", byId);
                var to = End(edge, "to", byId);
                if (to == trigger || from == to)
                {
                    throw Invalid($"The edge {nodes[from].Id} → {nodes[to].Id} is not allowed.");
                }
                var branch = edge.TryGetProperty("branch", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
                if (nodes[from].IsCondition && branch is not ("then" or "else"))
                {
                    throw Invalid($"The edge leaving condition '{nodes[from].Id}' needs a branch, 'then' or 'else'.");
                }
                edges.Add(new GraphEdge(from, to, nodes[from].IsCondition ? branch : null, Always: false));
            }
        }
        else if (definition.TryGetProperty("edges", out var given) && given.ValueKind != JsonValueKind.Null)
        {
            throw Invalid("'edges' must be a list.");
        }

        return new WorkflowGraph(nodes, edges, trigger, settings);
    }

    private static int End(JsonElement edge, string name, Dictionary<string, int> byId)
    {
        if (edge.ValueKind != JsonValueKind.Object || !edge.TryGetProperty(name, out var end) || end.ValueKind != JsonValueKind.String
            || !byId.TryGetValue(end.GetString()!, out var index))
        {
            throw Invalid($"Every edge needs a '{name}' naming a node of the workflow.");
        }
        return index;
    }

    // ---------- schemaVersion 1 ----------

    private static WorkflowGraph FromLists(JsonElement definition, WorkflowSettings settings)
    {
        if (!definition.TryGetProperty("trigger", out var triggerElement) || triggerElement.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("The workflow has no trigger.");
        }

        var nodes = new List<GraphNode> { ReadNode(triggerElement, "trigger", 0) };
        var edges = new List<GraphEdge>();
        var seen = new HashSet<string> { nodes[0].Id };

        // trigger → steps, chained: the next step runs whether the previous one succeeded or not.
        var last = AppendChain(nodes, edges, ReadList(definition, "steps"), from: 0, branch: null, seen);

        var hasCondition = Present(definition, "condition", out var conditionElement);
        var hasThen = Present(definition, "then", out _);
        var hasElse = Present(definition, "else", out _);
        if (!hasCondition)
        {
            if (hasThen || hasElse)
            {
                throw Invalid("'then' and 'else' are only allowed with a 'condition'.");
            }
        }
        else
        {
            if (!(hasThen && hasElse))
            {
                throw Invalid("A condition needs both 'then' and 'else'; either may be an empty list.");
            }
            if (conditionElement.ValueKind != JsonValueKind.Object)
            {
                throw Invalid("'condition' must be an object.");
            }

            var condition = ReadNode(conditionElement, "condition", nodes.Count);
            if (!condition.IsCondition)
            {
                throw Invalid($"Condition '{condition.Id}' must have the type '{Condition.NodeType}'.");
            }
            if (!seen.Add(condition.Id))
            {
                throw Invalid($"The node id '{condition.Id}' is used twice.");
            }
            nodes.Add(condition);
            edges.Add(new GraphEdge(last, condition.Index, null, Always: true));

            // The two branches never run together, so they may reuse each other's ids.
            AppendChain(nodes, edges, ReadList(definition, "then"), condition.Index, "then", [.. seen]);
            AppendChain(nodes, edges, ReadList(definition, "else"), condition.Index, "else", [.. seen]);
        }

        if (nodes.Count > WorkflowDefinition.MaxNodes)
        {
            throw Invalid($"The workflow holds more than {WorkflowDefinition.MaxNodes} nodes.");
        }

        return new WorkflowGraph(nodes, edges, 0, settings);
    }

    // Appends a v1 list as a chain after "from" and returns the index of its last node (or "from").
    private static int AppendChain(List<GraphNode> nodes, List<GraphEdge> edges, List<JsonElement> list, int from, string? branch, HashSet<string> seen)
    {
        var previous = from;
        var first = true;
        foreach (var element in list)
        {
            var node = ReadNode(element, branch ?? "steps", nodes.Count);
            if (node.IsCondition)
            {
                throw Invalid($"Node '{node.Id}': a condition cannot be a reaction of a list.");
            }
            if (!seen.Add(node.Id))
            {
                throw Invalid($"The node id '{node.Id}' is used twice.");
            }
            nodes.Add(node);
            // Out of the condition the branch decides; inside a list a failure does not stop the next node.
            edges.Add(new GraphEdge(previous, node.Index, first ? branch : null, Always: !(first && branch is not null)));
            previous = node.Index;
            first = false;
        }
        return previous;
    }

    private static List<JsonElement> ReadList(JsonElement definition, string name)
    {
        if (!Present(definition, name, out var list))
        {
            return [];
        }
        if (list.ValueKind != JsonValueKind.Array)
        {
            throw Invalid($"'{name}' must be a list of reactions.");
        }
        return list.EnumerateArray().ToList();
    }

    private static bool Present(JsonElement definition, string name, out JsonElement value) =>
        definition.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

    // ---------- shared ----------

    private static readonly JsonElement NoParameters = JsonDocument.Parse("{}").RootElement.Clone();

    private static GraphNode ReadNode(JsonElement element, string where, int index)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Every item of '{where}' must be a node object.");
        }
        if (!element.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !NodeId().IsMatch(id.GetString()!))
        {
            throw Invalid($"Every node of '{where}' needs an 'id' of 1 to 32 lowercase letters, digits or '_', starting with a letter.");
        }
        if (!element.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString()!.Length == 0)
        {
            throw Invalid($"Node '{id.GetString()}' needs a 'type'.");
        }

        var parameters = NoParameters;
        if (element.TryGetProperty("params", out var given) && given.ValueKind != JsonValueKind.Null)
        {
            if (given.ValueKind != JsonValueKind.Object)
            {
                throw Invalid($"Node '{id.GetString()}' needs a 'params' object.");
            }
            parameters = given.Clone();
        }

        return new GraphNode(index, id.GetString()!, type.GetString()!, parameters);
    }

    // Kahn's algorithm, always taking the lowest index that is ready, so the order is deterministic
    // and follows the document. Only what the trigger reaches is listed.
    private static List<int> TopologicalOrder(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, int trigger)
    {
        var indegree = new int[nodes.Count];
        foreach (var edge in edges)
        {
            indegree[edge.To]++;
        }

        var outgoing = edges.ToLookup(e => e.From);
        var ready = new PriorityQueue<int, int>();
        for (var i = 0; i < nodes.Count; i++)
        {
            if (indegree[i] == 0)
            {
                ready.Enqueue(i, i);
            }
        }

        var sorted = new List<int>();
        while (ready.TryDequeue(out var index, out _))
        {
            sorted.Add(index);
            foreach (var edge in outgoing[index])
            {
                if (--indegree[edge.To] == 0)
                {
                    ready.Enqueue(edge.To, edge.To);
                }
            }
        }

        if (sorted.Count != nodes.Count)
        {
            throw Invalid("The edges of the workflow form a cycle.");
        }

        var reached = new HashSet<int> { trigger };
        foreach (var index in sorted)
        {
            if (reached.Contains(index))
            {
                foreach (var edge in outgoing[index])
                {
                    reached.Add(edge.To);
                }
            }
        }

        return sorted.Where(i => i != trigger && reached.Contains(i)).ToList();
    }

    private static PermanentNodeException Invalid(string message) => new("invalid_definition", message);

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$")]
    private static partial Regex NodeId();
}
