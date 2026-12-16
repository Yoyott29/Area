using System.Globalization;
using System.Text.Json;
using Area.Abstractions;
using Area.Core.Workflows;

namespace Area.Engine.Runs;

/// <summary>
/// The operators of a core.condition rule. Text comparisons ignore case (ordinal, culture-free).
/// A null left value counts as empty: it equals nothing and contains nothing. Values typed in a form
/// arrive as text, so a text that reads as a number or a boolean compares with one ("5" equals 5).
/// is_true / is_false test truthiness: true, a non-zero number, a non-empty text other than
/// "false" / "0" / "no" / "off", a non-empty list or object.
/// </summary>
public static class ConditionOperators
{
    /// <summary>The operator names of the published schema, in its order.</summary>
    public static IReadOnlyList<string> Names => WorkflowDefinition.ConditionOperators;

    private const StringComparison TextComparison = StringComparison.OrdinalIgnoreCase;

    public static bool TakesNoRight(string op) => WorkflowDefinition.TakesNoRight(op);

    /// <summary>Throws invalid_condition, naming the operator, when the types cannot be compared.</summary>
    public static bool Apply(string op, JsonElement left, JsonElement? right) => op switch
    {
        "is_empty" => IsEmpty(left),
        "is_not_empty" => !IsEmpty(left),
        "is_true" => IsTruthy(left),
        "is_false" => !IsTruthy(left),
        "equals" => AreEqual(op, left, Need(op, right)),
        "not_equals" => !AreEqual(op, left, Need(op, right)),
        "contains" => Contains(op, left, Need(op, right)),
        "not_contains" => !Contains(op, left, Need(op, right)),
        "starts_with" => OnText(op, left, Need(op, right), (l, r) => l.StartsWith(r, TextComparison)),
        "ends_with" => OnText(op, left, Need(op, right), (l, r) => l.EndsWith(r, TextComparison)),
        "greater_than" => Compare(op, left, Need(op, right)) > 0,
        "less_than" => Compare(op, left, Need(op, right)) < 0,
        _ => throw new PermanentNodeException("invalid_condition", $"Unknown condition operator '{op}'."),
    };

    private static bool IsEmpty(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => true,
        JsonValueKind.String => value.GetString()!.Trim().Length == 0,
        JsonValueKind.Array => value.GetArrayLength() == 0,
        JsonValueKind.Object => !value.EnumerateObject().Any(),
        _ => false,
    };

    private static bool IsTruthy(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => value.GetDouble() != 0,
        JsonValueKind.String => value.GetString()!.Trim() is { Length: > 0 } text
            && !(text.Equals("false", TextComparison) || text == "0" || text.Equals("no", TextComparison) || text.Equals("off", TextComparison)),
        JsonValueKind.Array => value.GetArrayLength() > 0,
        JsonValueKind.Object => value.EnumerateObject().Any(),
        _ => false,
    };

    private static bool AreEqual(string op, JsonElement left, JsonElement right)
    {
        if (left.ValueKind == JsonValueKind.Null)
        {
            return right.ValueKind == JsonValueKind.Null;
        }

        return TryEqual(left, right) ?? throw Mismatch(op, left, right);
    }

    /// <summary>A list contains an item equal to right; a text (or a number, read as text) contains right as a substring.</summary>
    private static bool Contains(string op, JsonElement left, JsonElement right) => left.ValueKind switch
    {
        JsonValueKind.Null => false,
        JsonValueKind.Array => left.EnumerateArray().Any(item => TryEqual(item, right) == true),
        JsonValueKind.String or JsonValueKind.Number when Text(right) is { } r => Text(left)!.Contains(r, TextComparison),
        JsonValueKind.Object when right.ValueKind == JsonValueKind.String => left.TryGetProperty(right.GetString()!, out _),
        _ => throw Mismatch(op, left, right),
    };

    private static bool OnText(string op, JsonElement left, JsonElement right, Func<string, string, bool> test)
    {
        if (left.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        return Text(left) is { } l && Text(right) is { } r
            ? test(l, r)
            : throw Mismatch(op, left, right);
    }

    private static int Compare(string op, JsonElement left, JsonElement right)
    {
        if (Number(left) is { } l && Number(right) is { } r)
        {
            return l.CompareTo(r);
        }

        // Two ISO dates (or any two texts that are not numbers) compare as dates, then as text.
        if (left.ValueKind == JsonValueKind.String && right.ValueKind == JsonValueKind.String)
        {
            var a = left.GetString()!;
            var b = right.GetString()!;
            if (DateTimeOffset.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var da)
                && DateTimeOffset.TryParse(b, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var db))
            {
                return da.CompareTo(db);
            }
            return string.Compare(a, b, TextComparison);
        }

        throw Mismatch(op, left, right);
    }

    /// <summary>Null when the two values are not of comparable types.</summary>
    private static bool? TryEqual(JsonElement left, JsonElement right)
    {
        switch (left.ValueKind, right.ValueKind)
        {
            case (JsonValueKind.String, JsonValueKind.String):
                return string.Equals(left.GetString()!.Trim(), right.GetString()!.Trim(), TextComparison);
            case (JsonValueKind.Number, _) or (_, JsonValueKind.Number):
                return Number(left) is { } l && Number(right) is { } r && l == r;
            case (JsonValueKind.True or JsonValueKind.False, _) or (_, JsonValueKind.True or JsonValueKind.False):
                return Bool(left) is { } a && Bool(right) is { } b && a == b;
            case (JsonValueKind.Null, JsonValueKind.Null):
                return true;
            case (JsonValueKind.Null, _) or (_, JsonValueKind.Null):
                return false;
            default:
                return null;
        }
    }

    private static double? Number(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.String when double.TryParse(value.GetString()!.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null,
    };

    private static bool? Bool(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(value.GetString()!.Trim(), out var b) => b,
        _ => null,
    };

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        _ => null,
    };

    private static JsonElement Need(string op, JsonElement? right) =>
        right ?? throw new PermanentNodeException("invalid_condition", $"The '{op}' operator needs a 'right' value.");

    private static PermanentNodeException Mismatch(string op, JsonElement left, JsonElement right) =>
        new("invalid_condition", $"The '{op}' operator cannot compare {Describe(left)} with {Describe(right)}.");

    private static string Describe(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "a text",
        JsonValueKind.Number => "a number",
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Array => "a list",
        JsonValueKind.Object => "an object",
        _ => "null",
    };
}
