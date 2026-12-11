using System.Text.Json;
using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>
/// The optional core.condition node of a workflow: { "left": "{{trigger.labels}}", "operator":
/// "contains", "right": "bug" }. It is not a registered connector node: the executor evaluates it
/// after the steps and runs 'then' or 'else' depending on the result.
/// </summary>
/// <param name="Left">Exactly one reference, resolved against the outputs of the run so far.</param>
/// <param name="Right">Null for is_empty and is_not_empty, which take none.</param>
public sealed record Condition(string Id, string Left, string Operator, JsonElement? Right)
{
    /// <summary>The node type the schema fixes for a condition.</summary>
    public const string NodeType = "core.condition";

    /// <summary>
    /// Applies the operator to the resolved left value. A comparison the operator cannot make
    /// (greater_than on a text, contains on a number...) throws a <see cref="PermanentNodeException"/>
    /// with the code invalid_condition that names the operator.
    /// </summary>
    public bool Test(JsonElement left) => ConditionOperators.Apply(Operator, left, Right);

    /// <summary>Reads definition.condition. Throws invalid_definition when it breaks the published shape.</summary>
    public static Condition From(JsonElement condition)
    {
        if (condition.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("'condition' must be an object.");
        }

        var id = ReactionPlan.ReadId(condition, "condition");
        if (!condition.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != NodeType)
        {
            throw Invalid($"Condition '{id}' must have the type '{NodeType}'.");
        }

        if (!condition.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Condition '{id}' needs a 'params' object.");
        }

        if (!parameters.TryGetProperty("left", out var left) || left.ValueKind != JsonValueKind.String || !References.IsSingle(left.GetString()!))
        {
            throw Invalid($"Condition '{id}': 'left' must be exactly one reference, such as {{{{trigger.labels}}}}.");
        }

        if (!parameters.TryGetProperty("operator", out var op) || op.ValueKind != JsonValueKind.String || !ConditionOperators.Names.Contains(op.GetString()!))
        {
            throw Invalid($"Condition '{id}': 'operator' must be one of {string.Join(", ", ConditionOperators.Names)}.");
        }

        var name = op.GetString()!;
        var hasRight = parameters.TryGetProperty("right", out var right);
        if (ConditionOperators.TakesNoRight(name))
        {
            return hasRight
                ? throw Invalid($"Condition '{id}': '{name}' takes no 'right'.")
                : new Condition(id, left.GetString()!, name, null);
        }

        if (!hasRight || right.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid($"Condition '{id}': '{name}' needs a 'right' that is a text, a number or a boolean.");
        }

        return new Condition(id, left.GetString()!, name, right.Clone());
    }

    private static PermanentNodeException Invalid(string message) => new("invalid_definition", message);
}
