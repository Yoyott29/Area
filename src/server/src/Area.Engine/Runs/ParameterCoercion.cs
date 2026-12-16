using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>
/// After {{ }} resolution, fits a resolved value to the type the node's parameter record declares,
/// so "{{trigger.number}}" in a text field gives "42" and "{{trigger.count}} " in a number field
/// gives 42 instead of a type error. Only parameters that held a reference are touched: a literal
/// value was already checked at save time.
/// </summary>
public static class ParameterCoercion
{
    public static JsonElement Apply(JsonElement resolved, JsonElement raw, Type parametersType)
    {
        if (resolved.ValueKind != JsonValueKind.Object || raw.ValueKind != JsonValueKind.Object)
        {
            return resolved;
        }

        JsonObject? changed = null;
        foreach (var property in parametersType.GetProperties())
        {
            var key = NodeJson.ToKey(property.Name);
            if (!raw.TryGetProperty(key, out var given) || given.ValueKind != JsonValueKind.String
                || !given.GetString()!.Contains("{{") || !resolved.TryGetProperty(key, out var value))
            {
                continue;
            }

            if (Fit(value, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is { } fitted)
            {
                changed ??= JsonNode.Parse(resolved.GetRawText())!.AsObject();
                changed[key] = fitted.Node;
            }
        }

        return changed is null ? resolved : JsonSerializer.SerializeToElement(changed);
    }

    private sealed record Fitted(JsonNode? Node);

    private static Fitted? Fit(JsonElement value, Type target)
    {
        if (target == typeof(string))
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => null,
                // A reference to nothing reads as an empty text: [Required] then says "empty", not "missing".
                JsonValueKind.Null => new Fitted(JsonValue.Create("")),
                _ => new Fitted(JsonValue.Create(value.GetRawText())),
            };
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()!.Trim();
        if (target == typeof(int) || target == typeof(long) || target == typeof(short))
        {
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole) ? new Fitted(JsonValue.Create(whole)) : null;
        }
        if (target == typeof(double) || target == typeof(float) || target == typeof(decimal))
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? new Fitted(JsonValue.Create(number)) : null;
        }
        if (target == typeof(bool))
        {
            return bool.TryParse(text, out var flag) ? new Fitted(JsonValue.Create(flag)) : null;
        }
        return null;
    }
}
