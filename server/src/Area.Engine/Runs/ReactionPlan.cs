using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>A reaction node of a workflow definition: { id, type, params, label? }.</summary>
public sealed record ReactionNode(string Id, string Type, JsonElement Parameters);

/// <summary>
/// What follows the trigger in a workflow definition, in the format of
/// explorations/area-format/workflow.schema.json: 'steps' run in order, then the optional
/// 'condition' picks 'then' or 'else'.
/// </summary>
public sealed partial record ReactionPlan(
    IReadOnlyList<ReactionNode> Steps,
    Condition? Condition,
    IReadOnlyList<ReactionNode> Then,
    IReadOnlyList<ReactionNode> Else)
{
    /// <summary>True for a trigger-only workflow: the run ends with its poll, as it always did.</summary>
    public bool IsEmpty => Steps.Count == 0 && Condition is null;

    /// <summary>
    /// Reads steps, condition, then and else. Absent or null parts count as empty, so a definition
    /// that only has a trigger gives an empty plan; other root keys are left to the API's validation.
    /// A part that is present but breaks the published shape throws a <see cref="PermanentNodeException"/>
    /// with the code invalid_definition and a message naming the part.
    /// </summary>
    public static ReactionPlan From(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object)
        {
            return new ReactionPlan([], null, [], []);
        }

        var steps = ReadList(definition, "steps");
        var condition = Present(definition, "condition", out var given) ? Condition.From(given) : null;
        var hasThen = Present(definition, "then", out _);
        var hasElse = Present(definition, "else", out _);
        if (condition is not null && !(hasThen && hasElse))
        {
            throw Invalid($"Condition '{condition.Id}' needs both 'then' and 'else' (missing: {(hasThen ? "'else'" : hasElse ? "'then'" : "'then' and 'else'")}); either may be an empty list.");
        }

        if (condition is null && (hasThen || hasElse))
        {
            throw Invalid("'then' and 'else' are only allowed with a 'condition'.");
        }

        var plan = new ReactionPlan(steps, condition, ReadList(definition, "then"), ReadList(definition, "else"));
        plan.CheckIds(TriggerNode.From(definition)?.Id);
        return plan;
    }

    /// <summary>Reads a node id and checks the schema's nodeId pattern.</summary>
    internal static string ReadId(JsonElement node, string where)
    {
        if (!node.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !NodeId().IsMatch(id.GetString()!))
        {
            throw Invalid($"Every node of '{where}' needs an 'id' of 1 to 32 lowercase letters, digits or '_', starting with a letter.");
        }

        return id.GetString()!;
    }

    private static List<ReactionNode> ReadList(JsonElement definition, string name)
    {
        if (!Present(definition, name, out var list))
        {
            return [];
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw Invalid($"'{name}' must be a list of reactions.");
        }

        if (list.GetArrayLength() > 20)
        {
            throw Invalid($"'{name}' holds more than 20 reactions.");
        }

        return list.EnumerateArray().Select(item => ReadReaction(item, name)).ToList();
    }

    private static ReactionNode ReadReaction(JsonElement reaction, string where)
    {
        if (reaction.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Every item of '{where}' must be a node object.");
        }

        var id = ReadId(reaction, where);
        if (!reaction.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString()!.Length == 0)
        {
            throw Invalid($"Reaction '{id}' in '{where}' needs a 'type'.");
        }

        if (!reaction.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            throw Invalid($"Reaction '{id}' in '{where}' needs a 'params' object.");
        }

        return new ReactionNode(id, type.GetString()!, parameters.Clone());
    }

    /// <summary>
    /// Ids are unique along every path a run can take: trigger, steps, condition, then one branch.
    /// The two branches never run together, so they may reuse each other's ids.
    /// </summary>
    private void CheckIds(string? triggerId)
    {
        foreach (var branch in new[] { Then, Else })
        {
            var ids = new HashSet<string>();
            var path = new[] { triggerId }
                .Concat(Steps.Select(s => s.Id))
                .Append(Condition?.Id)
                .Concat(branch.Select(r => r.Id))
                .OfType<string>();
            var duplicate = path.FirstOrDefault(id => !ids.Add(id));
            if (duplicate is not null)
            {
                throw Invalid($"The node id '{duplicate}' is used twice.");
            }
        }
    }

    private static bool Present(JsonElement definition, string name, out JsonElement value) =>
        definition.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

    private static PermanentNodeException Invalid(string message) => new("invalid_definition", message);

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$")]
    private static partial Regex NodeId();
}
