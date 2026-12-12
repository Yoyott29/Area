using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;

namespace Area.Core.Workflows;

// Checks a workflow before it is saved (format: explorations/area-format, ADR 02).
// Returns every error found, with the path of the wrong field, for example
// "definition.steps[0].type". An empty list means the workflow is valid.
public class WorkflowValidator(INodeRegistry registry)
{
    private static readonly string[] Operators =
    [
        "equals", "not_equals", "contains", "not_contains", "starts_with", "ends_with",
        "greater_than", "less_than", "is_empty", "is_not_empty",
    ];

    public List<ValidationError> Validate(JsonElement definition)
    {
        var errors = new List<ValidationError>();
        var ids = new List<string>();

        if (definition.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError("definition", "The workflow must be a JSON object."));
            return errors;
        }

        if (!definition.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number || version.ToString() != "1")
        {
            errors.Add(new ValidationError("definition.schemaVersion", "Must be 1."));
        }

        // The trigger: one action, its id is always "trigger".
        if (definition.TryGetProperty("trigger", out var trigger))
        {
            CheckNode(trigger, "definition.trigger", NodeKind.Trigger, ids, errors);
            if (trigger.ValueKind == JsonValueKind.Object
                && trigger.TryGetProperty("id", out var triggerId)
                && triggerId.ToString() != "trigger")
            {
                errors.Add(new ValidationError("definition.trigger.id", "The trigger's id must be 'trigger'."));
            }
        }
        else
        {
            errors.Add(new ValidationError("definition.trigger", "A workflow needs a trigger."));
        }

        // The reactions that always run.
        var stepCount = CheckReactionList(definition, "steps", ids, errors);

        // Optional condition, with a "then" and an "else" list.
        if (definition.TryGetProperty("condition", out var condition))
        {
            CheckCondition(condition, ids, errors);
            CheckReactionList(definition, "then", ids, errors);
            CheckReactionList(definition, "else", ids, errors);
        }
        else if (stepCount == 0)
        {
            errors.Add(new ValidationError("definition.steps", "Without a condition, the workflow needs at least one reaction."));
        }

        return errors;
    }

    // Checks a list of reactions ("steps", "then" or "else") and returns its size.
    private int CheckReactionList(JsonElement definition, string name, List<string> ids, List<ValidationError> errors)
    {
        var path = "definition." + name;
        if (!definition.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new ValidationError(path, "Must be a list of reactions (it may be empty)."));
            return 0;
        }

        var count = 0;
        foreach (var reaction in list.EnumerateArray())
        {
            CheckNode(reaction, $"{path}[{count}]", NodeKind.Reaction, ids, errors);
            count++;
        }
        return count;
    }

    // Checks one trigger or reaction: { "id": ..., "type": ..., "params": { ... } }.
    private void CheckNode(JsonElement node, string path, NodeKind kind, List<string> ids, List<ValidationError> errors)
    {
        if (!CheckIdAndParams(node, path, ids, errors))
        {
            return;
        }

        var type = node.TryGetProperty("type", out var typeElement) ? typeElement.ToString() : "";
        var nodeType = registry.Find(type);
        if (nodeType == null)
        {
            errors.Add(new ValidationError(path + ".type", $"Unknown node type '{type}'."));
            return;
        }
        if (nodeType.Kind != kind)
        {
            var expected = kind == NodeKind.Trigger ? "an action" : "a reaction";
            errors.Add(new ValidationError(path + ".type", $"'{type}' is not {expected}."));
            return;
        }

        // Each node checks its own params ([Required], [Range]...).
        var parameters = node.GetProperty("params");
        foreach (var error in nodeType.Validate(parameters))
        {
            // A param like "{{ trigger.title }}" only gets its real value when the workflow runs,
            // so it can't be checked now (the node checks it again at run time).
            if (parameters.TryGetProperty(error.Path, out var value) && value.ToString().Contains("{{"))
            {
                continue;
            }
            var errorPath = error.Path == "" ? path + ".params" : $"{path}.params.{error.Path}";
            errors.Add(new ValidationError(errorPath, error.Message));
        }
    }

    // Checks the condition: { "id": ..., "type": "core.condition", "params": { "left", "operator", "right" } }.
    private static void CheckCondition(JsonElement condition, List<string> ids, List<ValidationError> errors)
    {
        var path = "definition.condition";
        if (!CheckIdAndParams(condition, path, ids, errors))
        {
            return;
        }

        if (!condition.TryGetProperty("type", out var type) || type.ToString() != "core.condition")
        {
            errors.Add(new ValidationError(path + ".type", "The condition's type must be 'core.condition'."));
        }

        var parameters = condition.GetProperty("params");
        if (!parameters.TryGetProperty("left", out var left) || !left.ToString().StartsWith("{{"))
        {
            errors.Add(new ValidationError(path + ".params.left", "Must be a reference, for example '{{ trigger.title }}'."));
        }

        var op = parameters.TryGetProperty("operator", out var opElement) ? opElement.ToString() : "";
        if (!Operators.Contains(op))
        {
            errors.Add(new ValidationError(path + ".params.operator", "Must be one of: " + string.Join(", ", Operators) + "."));
        }
        else if (op != "is_empty" && op != "is_not_empty" && !parameters.TryGetProperty("right", out _))
        {
            errors.Add(new ValidationError(path + ".params.right", $"'{op}' needs a 'right' value."));
        }
    }

    // Every node needs a unique id and a "params" object. Returns false if the node can't be checked further.
    private static bool CheckIdAndParams(JsonElement node, string path, List<string> ids, List<ValidationError> errors)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path, "Must be an object with an id, a type and params."));
            return false;
        }

        if (!node.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || id.ToString() == "")
        {
            errors.Add(new ValidationError(path + ".id", "Every node needs an id."));
        }
        else if (ids.Contains(id.ToString()))
        {
            // The engine saves one run step per node id, so two nodes can't share one.
            errors.Add(new ValidationError(path + ".id", $"The id '{id}' is used twice."));
        }
        else
        {
            ids.Add(id.ToString());
        }

        if (!node.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path + ".params", "Must be an object (it may be empty)."));
            return false;
        }
        return true;
    }
}
