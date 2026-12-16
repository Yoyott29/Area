using System.Text.Json;

namespace Area.Core.Workflows;

/// <summary>The optional "settings" object of a workflow definition (schemaVersion 1 and 2).</summary>
/// <param name="RetryOnFailure">A failed reaction is tried once more after about 3 s.</param>
/// <param name="NotifyOnFailure">A failed run (or a dead-lettered poll) sends an email to the owner.</param>
public sealed record WorkflowSettings(bool RetryOnFailure, bool NotifyOnFailure)
{
    public static readonly WorkflowSettings Default = new(false, false);
}

/// <summary>
/// Lenient readers of a stored workflow definition, for both schema versions: they never throw and
/// skip what they cannot read. The definition is assumed to have passed <see cref="WorkflowValidator"/>.
/// </summary>
public static class WorkflowDefinition
{
    /// <summary>The id of the trigger node, fixed by the schema.</summary>
    public const string TriggerId = "trigger";

    /// <summary>The condition node type: evaluated by the engine, not a registered node.</summary>
    public const string ConditionType = "core.condition";

    /// <summary>Most nodes a workflow may hold, trigger and conditions included.</summary>
    public const int MaxNodes = 60;

    /// <summary>Operators of a core.condition rule, in the published order.</summary>
    public static readonly IReadOnlyList<string> ConditionOperators =
    [
        "equals", "not_equals", "contains", "not_contains", "starts_with", "ends_with",
        "greater_than", "less_than", "is_empty", "is_not_empty", "is_true", "is_false",
    ];

    /// <summary>The ways a core.condition is written: rules (one or a list) or a JavaScript expression.</summary>
    public static readonly IReadOnlyList<string> ConditionModes = ["rules", "code"];

    /// <summary>Operators that read only the left value.</summary>
    public static bool TakesNoRight(string op) => op is "is_empty" or "is_not_empty" or "is_true" or "is_false";

    /// <summary>1 or 2 for a known schema, 0 otherwise.</summary>
    public static int SchemaVersion(JsonElement definition) =>
        definition.ValueKind == JsonValueKind.Object
        && definition.TryGetProperty("schemaVersion", out var version)
        && version.ValueKind == JsonValueKind.Number
        && version.TryGetInt32(out var number)
        && number is 1 or 2
            ? number
            : 0;

    /// <summary>True for a schemaVersion 2 graph (nodes + edges).</summary>
    public static bool IsGraph(JsonElement definition) => SchemaVersion(definition) == 2;

    /// <summary>The trigger's node type ("github.new_issue"), or null when there is none.</summary>
    public static string? TriggerType(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (IsGraph(definition))
        {
            return GraphNodes(definition)
                .Where(n => Text(n, "id") == TriggerId)
                .Select(n => Text(n, "type"))
                .FirstOrDefault();
        }

        return definition.TryGetProperty("trigger", out var trigger) ? Text(trigger, "type") : null;
    }

    /// <summary>Every node type the workflow uses, trigger first, each once (core.condition included).</summary>
    public static IReadOnlyList<string> NodeTypes(JsonElement definition) =>
        AllNodes(definition).Select(n => Text(n, "type")).OfType<string>().Where(t => t.Length > 0).Distinct().ToList();

    /// <summary>Every node id the workflow uses, in document order.</summary>
    public static IReadOnlyList<string> NodeIds(JsonElement definition) =>
        AllNodes(definition).Select(n => Text(n, "id")).OfType<string>().ToList();

    /// <summary>The service ids of <see cref="NodeTypes"/> ("github", "core"...), each once.</summary>
    public static IReadOnlyList<string> ServiceIds(JsonElement definition) =>
        NodeTypes(definition).Select(t => t.Split('.')[0]).Distinct().ToList();

    /// <summary>How many nodes the workflow holds, trigger and conditions included.</summary>
    public static int NodeCount(JsonElement definition) => AllNodes(definition).Count();

    /// <summary>The settings, false where absent or not a boolean.</summary>
    public static WorkflowSettings Settings(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object
            || !definition.TryGetProperty("settings", out var settings)
            || settings.ValueKind != JsonValueKind.Object)
        {
            return WorkflowSettings.Default;
        }

        return new WorkflowSettings(Flag(settings, "retryOnFailure"), Flag(settings, "notifyOnFailure"));
    }

    private static bool Flag(JsonElement settings, string name) =>
        settings.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>Every node object, in document order: v2 nodes, or v1 trigger, steps, condition, then, else.</summary>
    private static IEnumerable<JsonElement> AllNodes(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        if (IsGraph(definition))
        {
            foreach (var node in GraphNodes(definition))
            {
                yield return node;
            }
            yield break;
        }

        foreach (var part in new[] { "trigger", "steps", "condition", "then", "else" })
        {
            if (!definition.TryGetProperty(part, out var value))
            {
                continue;
            }
            if (value.ValueKind == JsonValueKind.Object)
            {
                yield return value;
            }
            else if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var node in value.EnumerateArray().Where(n => n.ValueKind == JsonValueKind.Object))
                {
                    yield return node;
                }
            }
        }
    }

    private static IEnumerable<JsonElement> GraphNodes(JsonElement definition) =>
        definition.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array
            ? nodes.EnumerateArray().Where(n => n.ValueKind == JsonValueKind.Object)
            : [];

    private static string? Text(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
