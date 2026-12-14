using System.Text.Json;

namespace Area.Engine.Runs;

/// <summary>The trigger of a workflow definition: the only part of the snapshot a poll needs.</summary>
public sealed record TriggerNode(string Id, string Type, JsonElement Parameters)
{
    private static readonly JsonElement NoParameters = JsonDocument.Parse("{}").RootElement.Clone();

    /// <summary>Reads definition.trigger (id, type, params), the shape of explorations/area-format.
    /// Null when the definition has no usable trigger: the run cannot be attributed to a node.</summary>
    public static TriggerNode? From(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object
            || !definition.TryGetProperty("trigger", out var trigger)
            || trigger.ValueKind != JsonValueKind.Object
            || !trigger.TryGetProperty("id", out var id)
            || id.ValueKind != JsonValueKind.String
            || !trigger.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var parameters = trigger.TryGetProperty("params", out var given) ? given.Clone() : NoParameters;
        return new TriggerNode(id.GetString()!, type.GetString()!, parameters);
    }
}
