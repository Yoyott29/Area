using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>
/// Replaces {{ node_id.key }} in reaction parameters with a value from an earlier node's output, in
/// the syntax of explorations/area-format/workflow.schema.json: a node id, then one or more keys
/// separated by dots ({{trigger.title}}, {{ archive.file_url }}). A key made of digits indexes a list.
/// A string that is exactly one reference takes the referenced value with its JSON type; a reference
/// inside longer text is replaced by its text. No expressions.
/// </summary>
public static partial class References
{
    /// <param name="outputs">The outputs known so far in this run, by node id.</param>
    public static JsonElement Resolve(JsonElement parameters, IReadOnlyDictionary<string, JsonElement> outputs)
    {
        var resolved = Walk(JsonNode.Parse(parameters.GetRawText()), outputs);
        return JsonSerializer.SerializeToElement(resolved);
    }

    /// <summary>True when the whole text is one reference, the form a condition's 'left' must have.</summary>
    public static bool IsSingle(string text) => Whole(text) is not null;

    /// <summary>The value of a text that is exactly one reference, with its JSON type.</summary>
    public static JsonElement ResolveSingle(string text, IReadOnlyDictionary<string, JsonElement> outputs) =>
        Lookup(Whole(text) ?? throw new PermanentNodeException("invalid_reference", $"'{text}' is not one {{{{ node.key }}}} reference."), outputs);

    private static JsonNode? Walk(JsonNode? node, IReadOnlyDictionary<string, JsonElement> outputs) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(p => KeyValuePair.Create(p.Key, Walk(p.Value, outputs)))),
        JsonArray array => new JsonArray(array.Select(item => Walk(item, outputs)).ToArray()),
        JsonValue value when value.GetValueKind() == JsonValueKind.String => Substitute(value.GetValue<string>(), outputs),
        _ => node?.DeepClone(),
    };

    private static JsonNode? Substitute(string text, IReadOnlyDictionary<string, JsonElement> outputs)
    {
        if (Whole(text) is { } whole)
        {
            return JsonNode.Parse(Lookup(whole, outputs).GetRawText());
        }

        return JsonValue.Create(Reference().Replace(text, match => AsText(Lookup(match, outputs))));
    }

    private static Match? Whole(string text)
    {
        var match = Reference().Match(text);
        return match.Success && match.Index == 0 && match.Length == text.Length ? match : null;
    }

    private static JsonElement Lookup(Match reference, IReadOnlyDictionary<string, JsonElement> outputs)
    {
        var nodeId = reference.Groups["node"].Value;
        if (!outputs.TryGetValue(nodeId, out var value))
        {
            // Also the case of an earlier reaction that failed: it left no output to read.
            throw new PermanentNodeException("invalid_reference", $"'{reference.Value}': no earlier node of this run named '{nodeId}' produced an output.");
        }

        var path = nodeId;
        foreach (Capture key in reference.Groups["key"].Captures)
        {
            path += "." + key.Value;
            if (!TryStep(value, key.Value, out value))
            {
                throw new PermanentNodeException("invalid_reference", $"'{reference.Value}': '{path}' does not exist.");
            }
        }

        return value;
    }

    private static bool TryStep(JsonElement current, string key, out JsonElement next)
    {
        next = default;
        return current.ValueKind switch
        {
            JsonValueKind.Object => current.TryGetProperty(key, out next),
            JsonValueKind.Array => int.TryParse(key, out var index)
                && index >= 0
                && index < current.GetArrayLength()
                && (next = current[index]).ValueKind != JsonValueKind.Undefined,
            _ => false,
        };
    }

    private static string AsText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Null => "",
        _ => value.GetRawText(),
    };

    // The 'left' pattern of the schema: a node id, then at least one .key.
    [GeneratedRegex(@"\{\{\s*(?<node>[a-z][a-z0-9_]*)(?:\.(?<key>[A-Za-z0-9_]+))+\s*\}\}")]
    private static partial Regex Reference();
}
