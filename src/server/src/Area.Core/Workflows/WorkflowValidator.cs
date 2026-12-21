using System.Text.Json;
using Area.Abstractions;
using Area.Core.Catalog;
using Area.Core.Registry;

namespace Area.Core.Workflows;

// Checks a workflow before it is saved (format: explorations/area-format, ADR 02).
// Returns every error found, with the path of the wrong field, for example
// "definition.steps[0].type", a stable code and a French message. An empty list means the workflow is valid.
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
        var scope = new ReferenceScope();

        if (definition.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError("definition", ValidationCodes.BadFormat,
                "Le workflow doit être un objet JSON avec un schemaVersion, un trigger et des steps.",
                ValidationParams.Of((ValidationParams.Field, "definition"))));
            return errors;
        }

        if (!definition.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number || version.ToString() != "1")
        {
            errors.Add(new ValidationError("definition.schemaVersion", ValidationCodes.UnsupportedSchemaVersion,
                "La version de schéma doit valoir 1, la seule que ce serveur sait lire.",
                ValidationParams.Of((ValidationParams.Supported, 1))));
        }

        // The trigger: one action, its id is always "trigger".
        if (definition.TryGetProperty("trigger", out var trigger))
        {
            CheckNode(trigger, "definition.trigger", NodeKind.Trigger, ids, scope, errors);
            if (trigger.ValueKind == JsonValueKind.Object
                && trigger.TryGetProperty("id", out var triggerId)
                && triggerId.ToString() != "trigger")
            {
                errors.Add(new ValidationError("definition.trigger.id", ValidationCodes.NotAllowed,
                    "L'identifiant du déclencheur doit être 'trigger'.",
                    ValidationParams.Of((ValidationParams.Field, "id"), (ValidationParams.Allowed, "trigger"))));
            }
        }
        else
        {
            errors.Add(new ValidationError("definition.trigger", ValidationCodes.MissingField,
                "Le workflow doit avoir un déclencheur : ajoutez un objet trigger.",
                ValidationParams.Of((ValidationParams.Field, "trigger"))));
        }

        // The reactions that always run.
        var stepCount = CheckReactionList(definition, "steps", ids, scope, errors);

        // Optional condition, with a "then" and an "else" list. Only one branch runs, so each one reads
        // the trigger, the steps and its own earlier reactions, never the other branch.
        if (definition.TryGetProperty("condition", out var condition))
        {
            CheckCondition(condition, ids, scope, errors);
            var thenCount = CheckReactionList(definition, "then", ids, scope.Branch(), errors);
            var elseCount = CheckReactionList(definition, "else", ids, scope.Branch(), errors);

            // One branch may be empty (the run then simply ends), but a workflow that can never react is
            // not an AREA.
            if (stepCount + thenCount + elseCount == 0)
            {
                errors.Add(new ValidationError("definition.then", ValidationCodes.EmptyValue,
                    "Le workflow doit contenir au moins une réaction : ajoutez-en une dans steps, then ou else.",
                    ValidationParams.Of((ValidationParams.Field, "then"))));
            }
        }
        else if (stepCount == 0)
        {
            errors.Add(new ValidationError("definition.steps", ValidationCodes.EmptyValue,
                "Sans condition, le workflow doit contenir au moins une réaction : ajoutez-en une dans steps.",
                ValidationParams.Of((ValidationParams.Field, "steps"))));
        }

        return errors;
    }

    // Checks a list of reactions ("steps", "then" or "else") and returns its size.
    private int CheckReactionList(
        JsonElement definition, string name, List<string> ids, ReferenceScope scope, List<ValidationError> errors)
    {
        var path = "definition." + name;
        if (!definition.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                $"Le champ {name} doit être une liste de réactions (elle peut être vide : []).",
                ValidationParams.Of((ValidationParams.Field, name))));
            return 0;
        }

        var count = 0;
        foreach (var reaction in list.EnumerateArray())
        {
            CheckNode(reaction, $"{path}[{count}]", NodeKind.Reaction, ids, scope, errors);
            count++;
        }
        return count;
    }

    // Checks one trigger or reaction: { "id": ..., "type": ..., "params": { ... } }.
    // Its references are checked against the nodes before it, then its outputs become readable by the next ones.
    private void CheckNode(
        JsonElement node, string path, NodeKind kind, List<string> ids, ReferenceScope scope, List<ValidationError> errors)
    {
        if (!CheckIdAndParams(node, path, ids, errors))
        {
            return;
        }

        var parameters = node.GetProperty("params");
        foreach (var parameter in parameters.EnumerateObject())
        {
            scope.CheckValue(parameter.Value, $"{path}.params.{parameter.Name}", errors);
        }

        var type = node.TryGetProperty("type", out var typeElement) ? typeElement.ToString() : "";
        var nodeType = registry.Find(type);
        if (nodeType == null)
        {
            errors.Add(new ValidationError(path + ".type", ValidationCodes.UnknownNodeType,
                $"Le type de nœud '{type}' n'existe pas : choisissez un type publié dans about.json.",
                ValidationParams.Of((ValidationParams.Type, type))));
            scope.Add(node, null);
            return;
        }
        if (nodeType.Kind != kind)
        {
            var expected = kind == NodeKind.Trigger ? "une action" : "une réaction";
            errors.Add(new ValidationError(path + ".type", ValidationCodes.NotAllowed,
                $"'{type}' n'est pas {expected} : ce type ne peut pas être utilisé à cet endroit.",
                ValidationParams.Of((ValidationParams.Field, "type"), (ValidationParams.Value, type))));
            scope.Add(node, null);
            return;
        }

        // Each node checks its own params ([Required], [Range]...).
        foreach (var error in nodeType.Validate(parameters))
        {
            // A param like "{{ trigger.title }}" only gets its real value when the workflow runs, so its
            // value can't be checked now (the node checks it again at run time); the reference itself was.
            if (parameters.TryGetProperty(error.Path, out var value) && value.ToString().Contains("{{"))
            {
                continue;
            }
            var errorPath = error.Path == "" ? path + ".params" : $"{path}.params.{error.Path}";
            errors.Add(new ValidationError(errorPath, error.Code, error.Message, error.Params));
        }
        scope.Add(node, Schemas.Outputs(nodeType.OutputType));
    }

    // Checks the condition: { "id": ..., "type": "core.condition", "params": { "left", "operator", "right" } }.
    private static void CheckCondition(
        JsonElement condition, List<string> ids, ReferenceScope scope, List<ValidationError> errors)
    {
        var path = "definition.condition";
        if (!CheckIdAndParams(condition, path, ids, errors))
        {
            return;
        }

        if (!condition.TryGetProperty("type", out var type) || type.ToString() != "core.condition")
        {
            errors.Add(new ValidationError(path + ".type", ValidationCodes.NotAllowed,
                "Le type de la condition doit être 'core.condition'.",
                ValidationParams.Of((ValidationParams.Field, "type"), (ValidationParams.Allowed, "core.condition"))));
        }

        var parameters = condition.GetProperty("params");
        if (!parameters.TryGetProperty("left", out var left)
            || left.ValueKind != JsonValueKind.String || !ReferenceSyntax.IsSingle(left.GetString()!))
        {
            errors.Add(new ValidationError(path + ".params.left", ValidationCodes.InvalidReference,
                "Le champ left doit être une référence, par exemple '{{ trigger.title }}'.",
                ValidationParams.Of((ValidationParams.Field, "left"))));
        }
        else
        {
            // 'right' is a literal: the engine never resolves it.
            scope.CheckText(left.GetString()!, path + ".params.left", errors);
        }

        var op = parameters.TryGetProperty("operator", out var opElement) ? opElement.ToString() : "";
        if (!Operators.Contains(op))
        {
            errors.Add(new ValidationError(path + ".params.operator", ValidationCodes.NotAllowed,
                "Le champ operator doit valoir l'une de ces valeurs : " + string.Join(", ", Operators) + ".",
                ValidationParams.Of((ValidationParams.Field, "operator"), (ValidationParams.Allowed, string.Join(", ", Operators)))));
        }
        else if (op != "is_empty" && op != "is_not_empty" && !parameters.TryGetProperty("right", out _))
        {
            errors.Add(new ValidationError(path + ".params.right", ValidationCodes.MissingField,
                $"L'opérateur '{op}' a besoin d'une valeur de comparaison : ajoutez le champ right.",
                ValidationParams.Of((ValidationParams.Field, "right"))));
        }
    }

    // Every node needs a unique id and a "params" object. Returns false if the node can't be checked further.
    private static bool CheckIdAndParams(JsonElement node, string path, List<string> ids, List<ValidationError> errors)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                "Chaque nœud doit être un objet avec un id, un type et des params."));
            return false;
        }

        if (!node.TryGetProperty("id", out var id) || id.ValueKind == JsonValueKind.Null)
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.MissingField,
                "Chaque nœud doit avoir un identifiant : ajoutez le champ id.",
                ValidationParams.Of((ValidationParams.Field, "id"))));
        }
        else if (id.ValueKind != JsonValueKind.String)
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.BadFormat,
                "L'identifiant d'un nœud doit être un texte, par exemple \"send_mail\".",
                ValidationParams.Of((ValidationParams.Field, "id"))));
        }
        else if (id.ToString() == "")
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.EmptyValue,
                "L'identifiant d'un nœud ne peut pas être vide.",
                ValidationParams.Of((ValidationParams.Field, "id"))));
        }
        else if (ids.Contains(id.ToString()))
        {
            // The engine saves one run step per node id, so two nodes can't share one.
            errors.Add(new ValidationError(path + ".id", ValidationCodes.DuplicateNodeId,
                $"L'identifiant '{id}' est déjà utilisé par un autre nœud : choisissez-en un autre.",
                ValidationParams.Of((ValidationParams.Id, id.ToString()))));
        }
        else
        {
            ids.Add(id.ToString());
        }

        if (!node.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path + ".params", ValidationCodes.InvalidParams,
                "Le champ params doit être un objet (il peut être vide : {}).",
                ValidationParams.Of((ValidationParams.Field, "params"))));
            return false;
        }
        return true;
    }
}
