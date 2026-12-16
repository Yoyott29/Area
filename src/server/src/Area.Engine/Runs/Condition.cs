using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Connectors.Logic;
using Area.Core.Workflows;

namespace Area.Engine.Runs;

/// <summary>One rule of a condition: left and right may hold {{ references }}, resolved at run time.</summary>
public sealed record ConditionRule(JsonElement Left, string Operator, JsonElement? Right);

/// <summary>
/// A core.condition node. Not a registered connector node: the executor evaluates it and only the
/// edges of the branch it picked ("then" or "else") stay active. Three written forms:
/// one rule { left, operator, right? }, a list { match: "all" | "any", rules: [...] }, or
/// JavaScript { mode: "code", expression }.
/// </summary>
/// <param name="Single">True for the one-rule form, recorded as { left, operator, right } like before.</param>
public sealed record Condition(string Id, IReadOnlyList<ConditionRule> Rules, bool MatchAny, string? Expression, bool Single)
{
    /// <summary>The node type the schema fixes for a condition.</summary>
    public const string NodeType = WorkflowDefinition.ConditionType;

    /// <summary>
    /// Resolves the references and applies the rules (or runs the expression). Returns what was
    /// compared, for the step's input, and the result. Throws a <see cref="PermanentNodeException"/>
    /// (invalid_reference, invalid_condition, code_error) when it cannot decide; the input then
    /// says how far it got.
    /// </summary>
    public bool Evaluate(IReadOnlyDictionary<string, JsonElement> outputs, JsonObject input, CancellationToken ct)
    {
        if (Expression is { } expression)
        {
            input["mode"] = "code";
            input["expression"] = expression;
            return JsSandbox.EvaluateBoolean(expression, outputs, ct);
        }

        if (Single)
        {
            var rule = Rules[0];
            input["left"] = ToNode(rule.Left);
            input["operator"] = rule.Operator;
            input["right"] = rule.Right is { } r ? ToNode(r) : null;
            var left = References.Resolve(rule.Left, outputs);
            input["left"] = ToNode(left);
            var right = rule.Right is { } given ? References.Resolve(given, outputs) : (JsonElement?)null;
            input["right"] = right is { } resolved ? ToNode(resolved) : null;
            return ConditionOperators.Apply(rule.Operator, left, right);
        }

        var evaluated = new JsonArray();
        input["match"] = MatchAny ? "any" : "all";
        input["rules"] = evaluated;
        foreach (var rule in Rules)
        {
            var entry = new JsonObject { ["left"] = ToNode(rule.Left), ["operator"] = rule.Operator };
            evaluated.Add(entry);
            var left = References.Resolve(rule.Left, outputs);
            entry["left"] = ToNode(left);
            var right = rule.Right is { } given ? References.Resolve(given, outputs) : (JsonElement?)null;
            if (right is { } resolved)
            {
                entry["right"] = ToNode(resolved);
            }
            var result = ConditionOperators.Apply(rule.Operator, left, right);
            entry["result"] = result;

            // Short-circuit like && and ||: a later rule is not evaluated once the answer is known.
            if (MatchAny && result)
            {
                return true;
            }
            if (!MatchAny && !result)
            {
                return false;
            }
        }
        return !MatchAny;
    }

    /// <summary>Reads a condition node. Throws invalid_definition when it breaks the published shape.</summary>
    public static Condition From(string id, JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Condition '{id}' needs a 'params' object.");
        }

        var mode = parameters.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
        if (mode == "code")
        {
            if (!parameters.TryGetProperty("expression", out var expression) || expression.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(expression.GetString()))
            {
                throw Invalid($"Condition '{id}': a code condition needs an 'expression'.");
            }
            return new Condition(id, [], false, expression.GetString()!, false);
        }

        if (parameters.TryGetProperty("rules", out var rules) && rules.ValueKind != JsonValueKind.Null)
        {
            if (rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() == 0)
            {
                throw Invalid($"Condition '{id}': 'rules' must be a non-empty list.");
            }
            var any = parameters.TryGetProperty("match", out var match) && match.ValueKind == JsonValueKind.String && match.GetString() == "any";
            return new Condition(id, rules.EnumerateArray().Select(r => Rule(id, r)).ToList(), any, null, false);
        }

        return new Condition(id, [Rule(id, parameters)], false, null, true);
    }

    private static ConditionRule Rule(string id, JsonElement rule)
    {
        if (rule.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Condition '{id}': every rule must be an object.");
        }

        if (!rule.TryGetProperty("left", out var left) || left.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            throw Invalid($"Condition '{id}' needs a 'left' value, such as {{{{trigger.labels}}}}.");
        }

        if (!rule.TryGetProperty("operator", out var op) || op.ValueKind != JsonValueKind.String || !ConditionOperators.Names.Contains(op.GetString()!))
        {
            throw Invalid($"Condition '{id}': 'operator' must be one of {string.Join(", ", ConditionOperators.Names)}.");
        }

        var name = op.GetString()!;
        if (ConditionOperators.TakesNoRight(name))
        {
            return new ConditionRule(left.Clone(), name, null);
        }

        if (!rule.TryGetProperty("right", out var right) || right.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid($"Condition '{id}': '{name}' needs a 'right' that is a text, a number or a boolean.");
        }

        return new ConditionRule(left.Clone(), name, right.Clone());
    }

    private static JsonNode? ToNode(JsonElement value) => JsonNode.Parse(value.GetRawText());

    private static PermanentNodeException Invalid(string message) => new("invalid_definition", message);
}
