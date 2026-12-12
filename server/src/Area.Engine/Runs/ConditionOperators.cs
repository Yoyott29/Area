using System.Text.Json;
using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>
/// The ten operators of a core.condition. Text comparisons ignore case (ordinal, culture-free) in
/// every operator: equals, contains, starts_with and ends_with all treat "Bug" and "bug" alike.
/// A null left value counts as empty: it equals nothing and contains nothing, and it is an error
/// only for greater_than and less_than, which need a number.
/// </summary>
public static class ConditionOperators
{
    /// <summary>The operator names of the published schema, in its order.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "equals", "not_equals",
        "contains", "not_contains",
        "starts_with", "ends_with",
        "greater_than", "less_than",
        "is_empty", "is_not_empty",
    ];

    private const StringComparison TextComparison = StringComparison.OrdinalIgnoreCase;

    public static bool TakesNoRight(string op) => op is "is_empty" or "is_not_empty";

    /// <summary>Throws invalid_condition, naming the operator, when the types cannot be compared.</summary>
    public static bool Apply(string op, JsonElement left, JsonElement? right) => op switch
    {
        "is_empty" => IsEmpty(left),
        "is_not_empty" => !IsEmpty(left),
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
        JsonValueKind.String => value.GetString()!.Length == 0,
        JsonValueKind.Array => value.GetArrayLength() == 0,
        JsonValueKind.Object => !value.EnumerateObject().Any(),
        _ => false,
    };

    private static bool AreEqual(string op, JsonElement left, JsonElement right)
    {
        if (left.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        return TryEqual(left, right) ?? throw Mismatch(op, left, right);
    }

    /// <summary>A list contains an item equal to right (items of another type never match); a text contains right as a substring.</summary>
    private static bool Contains(string op, JsonElement left, JsonElement right) => left.ValueKind switch
    {
        JsonValueKind.Null => false,
        JsonValueKind.Array => left.EnumerateArray().Any(item => TryEqual(item, right) == true),
        JsonValueKind.String when right.ValueKind == JsonValueKind.String => left.GetString()!.Contains(right.GetString()!, TextComparison),
        _ => throw Mismatch(op, left, right),
    };

    private static bool OnText(string op, JsonElement left, JsonElement right, Func<string, string, bool> test)
    {
        if (left.ValueKind == JsonValueKind.Null)
        {
            return false;
        }

        return left.ValueKind == JsonValueKind.String && right.ValueKind == JsonValueKind.String
            ? test(left.GetString()!, right.GetString()!)
            : throw Mismatch(op, left, right);
    }

    private static int Compare(string op, JsonElement left, JsonElement right) =>
        left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number
            ? left.GetDouble().CompareTo(right.GetDouble())
            : throw Mismatch(op, left, right);

    /// <summary>Null when the two values are not of comparable types.</summary>
    private static bool? TryEqual(JsonElement left, JsonElement right) => (left.ValueKind, right.ValueKind) switch
    {
        (JsonValueKind.String, JsonValueKind.String) => string.Equals(left.GetString(), right.GetString(), TextComparison),
        (JsonValueKind.Number, JsonValueKind.Number) => left.GetDouble() == right.GetDouble(),
        (JsonValueKind.True or JsonValueKind.False, JsonValueKind.True or JsonValueKind.False) => left.ValueKind == right.ValueKind,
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
