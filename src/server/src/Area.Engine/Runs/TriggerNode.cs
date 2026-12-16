using System.Text.Json;
using Area.Core.Workflows;

namespace Area.Engine.Runs;

/// <summary>The trigger of a workflow definition: the only part of the snapshot a poll needs.</summary>
public sealed record TriggerNode(string Id, string Type, JsonElement Parameters)
{
    private static readonly JsonElement NoParameters = JsonDocument.Parse("{}").RootElement.Clone();

    /// <summary>Reads the trigger: definition.trigger (schemaVersion 1) or the node "trigger" of
    /// definition.nodes (schemaVersion 2). Null when the definition has no usable trigger: the run
    /// cannot be attributed to a node.</summary>
    public static TriggerNode? From(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonElement trigger;
        if (WorkflowDefinition.IsGraph(definition))
        {
            if (!definition.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array)
            {
                return null;
            }
            trigger = nodes.EnumerateArray().FirstOrDefault(n =>
                n.ValueKind == JsonValueKind.Object
                && n.TryGetProperty("id", out var nodeId)
                && nodeId.ValueKind == JsonValueKind.String
                && nodeId.GetString() == WorkflowDefinition.TriggerId);
        }
        else if (!definition.TryGetProperty("trigger", out trigger))
        {
            return null;
        }

        if (trigger.ValueKind != JsonValueKind.Object
            || !trigger.TryGetProperty("id", out var id)
            || id.ValueKind != JsonValueKind.String
            || !trigger.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var parameters = trigger.TryGetProperty("params", out var given) && given.ValueKind == JsonValueKind.Object ? given.Clone() : NoParameters;
        return new TriggerNode(id.GetString()!, type.GetString()!, parameters);
    }
}
