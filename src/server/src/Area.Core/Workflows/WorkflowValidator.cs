using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Area.Core.Registry;

namespace Area.Core.Workflows;

// Checks a workflow before it is saved (format: explorations/area-format, ADR 02).
// schemaVersion 1: trigger, steps, optional condition with then / else lists.
// schemaVersion 2: a graph of nodes and edges (see the AREA contract).
// Returns every error found, with the path of the wrong field, for example
// "definition.nodes[3].params.content", a stable code and a French message. An empty list means the workflow is valid.
public partial class WorkflowValidator(INodeRegistry registry)
{
    private const int MaxRules = 20;
    private const int MaxExpressionLength = 2000;

    public List<ValidationError> Validate(JsonElement definition)
    {
        var errors = new List<ValidationError>();

        if (definition.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError("definition", ValidationCodes.BadFormat,
                "Le workflow doit être un objet JSON avec un schemaVersion, un déclencheur et des réactions."));
            return errors;
        }

        var version = WorkflowDefinition.SchemaVersion(definition);
        if (version == 0)
        {
            errors.Add(new ValidationError("definition.schemaVersion", ValidationCodes.UnsupportedSchemaVersion,
                "La version de schéma doit valoir 1 ou 2, les seules que ce serveur sait lire."));
        }

        CheckSettings(definition, errors);

        // An unknown version is still checked, in the shape it looks like, so every error shows at once.
        if (version == 2 || (version == 0 && definition.TryGetProperty("nodes", out _)))
        {
            ValidateGraph(definition, errors);
        }
        else
        {
            ValidateLists(definition, errors);
        }

        return errors;
    }

    // ---------- settings (both versions) ----------

    private static void CheckSettings(JsonElement definition, List<ValidationError> errors)
    {
        if (!definition.TryGetProperty("settings", out var settings) || settings.ValueKind == JsonValueKind.Null)
        {
            return;
        }

        if (settings.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError("definition.settings", ValidationCodes.BadFormat,
                "Le champ settings doit être un objet, par exemple { \"retryOnFailure\": true }."));
            return;
        }

        foreach (var name in new[] { "retryOnFailure", "notifyOnFailure" })
        {
            if (settings.TryGetProperty(name, out var value)
                && value.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null))
            {
                errors.Add(new ValidationError($"definition.settings.{name}", ValidationCodes.InvalidJson,
                    $"Le réglage {name} doit valoir true ou false."));
            }
        }
    }

    // ---------- schemaVersion 1 ----------

    private void ValidateLists(JsonElement definition, List<ValidationError> errors)
    {
        var ids = new List<string>();

        // The trigger: one action, its id is always "trigger".
        if (definition.TryGetProperty("trigger", out var trigger))
        {
            CheckNode(trigger, "definition.trigger", NodeKind.Trigger, ids, errors);
            if (trigger.ValueKind == JsonValueKind.Object
                && trigger.TryGetProperty("id", out var triggerId)
                && triggerId.ToString() != WorkflowDefinition.TriggerId)
            {
                errors.Add(new ValidationError("definition.trigger.id", ValidationCodes.NotAllowed,
                    "L'identifiant du déclencheur doit être 'trigger'."));
            }
        }
        else
        {
            errors.Add(new ValidationError("definition.trigger", ValidationCodes.MissingField,
                "Le workflow doit avoir un déclencheur : ajoutez un objet trigger."));
        }

        // The reactions that always run.
        var count = 1;
        var stepCount = CheckReactionList(definition, "steps", ids, errors);
        count += stepCount;

        // Optional condition, with a "then" and an "else" list.
        if (definition.TryGetProperty("condition", out var condition))
        {
            const string path = "definition.condition";
            if (CheckIdAndParams(condition, path, ids, errors))
            {
                if (!condition.TryGetProperty("type", out var type) || type.ToString() != WorkflowDefinition.ConditionType)
                {
                    errors.Add(new ValidationError(path + ".type", ValidationCodes.NotAllowed,
                        "Le type de la condition doit être 'core.condition'."));
                }
                CheckConditionParams(condition.GetProperty("params"), path + ".params", errors);
            }
            count += 1;
            count += CheckReactionList(definition, "then", ids, errors);
            count += CheckReactionList(definition, "else", ids, errors);
        }
        else if (stepCount == 0)
        {
            errors.Add(new ValidationError("definition.steps", ValidationCodes.EmptyValue,
                "Sans condition, le workflow doit contenir au moins une réaction : ajoutez-en une dans steps."));
        }

        if (count > WorkflowDefinition.MaxNodes)
        {
            errors.Add(new ValidationError("definition", ValidationCodes.OutOfRange,
                $"Un workflow ne peut pas contenir plus de {WorkflowDefinition.MaxNodes} nœuds (il en a {count})."));
        }
    }

    // Checks a list of reactions ("steps", "then" or "else") and returns its size.
    private int CheckReactionList(JsonElement definition, string name, List<string> ids, List<ValidationError> errors)
    {
        var path = "definition." + name;
        if (!definition.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                $"Le champ {name} doit être une liste de réactions (elle peut être vide : [])."));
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

    // Checks one trigger or reaction of a v1 list: { "id": ..., "type": ..., "params": { ... } }.
    private void CheckNode(JsonElement node, string path, NodeKind kind, List<string> ids, List<ValidationError> errors)
    {
        if (!CheckIdAndParams(node, path, ids, errors))
        {
            return;
        }

        var type = node.TryGetProperty("type", out var typeElement) ? typeElement.ToString() : "";
        CheckRegisteredNode(type, node.GetProperty("params"), path, kind, errors);
    }

    // ---------- schemaVersion 2 ----------

    private sealed record GraphNode(int Index, string Id, string? Type, bool IsCondition);

    private void ValidateGraph(JsonElement definition, List<ValidationError> errors)
    {
        if (!definition.TryGetProperty("nodes", out var nodesElement) || nodesElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new ValidationError("definition.nodes", ValidationCodes.BadFormat,
                "Le champ nodes doit être une liste de nœuds, avec au moins le déclencheur."));
            return;
        }

        var count = nodesElement.GetArrayLength();
        if (count > WorkflowDefinition.MaxNodes)
        {
            errors.Add(new ValidationError("definition.nodes", ValidationCodes.OutOfRange,
                $"Un workflow ne peut pas contenir plus de {WorkflowDefinition.MaxNodes} nœuds (il en a {count})."));
            return;
        }

        // Nodes: id, type, params, and each node's own rules.
        var ids = new List<string>();
        var nodes = new Dictionary<string, GraphNode>();
        var index = 0;
        foreach (var node in nodesElement.EnumerateArray())
        {
            var path = $"definition.nodes[{index}]";
            if (CheckGraphNode(node, path, ids, errors) is { } id)
            {
                var type = node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                nodes[id] = new GraphNode(index, id, type, type == WorkflowDefinition.ConditionType);
            }
            index++;
        }

        var hasTrigger = ids.Contains(WorkflowDefinition.TriggerId);
        if (!hasTrigger)
        {
            errors.Add(new ValidationError("definition.nodes", ValidationCodes.MissingField,
                "Le workflow doit avoir un déclencheur : un nœud d'identifiant 'trigger' dont le type est une action."));
        }
        else if (count < 2)
        {
            errors.Add(new ValidationError("definition.nodes", ValidationCodes.EmptyValue,
                "Le workflow doit contenir au moins une réaction ou une condition après le déclencheur."));
        }

        // Edges: existing ends, branches only out of a condition.
        var edges = new List<(int Index, string From, string To)>();
        if (definition.TryGetProperty("edges", out var edgesElement) && edgesElement.ValueKind != JsonValueKind.Null)
        {
            if (edgesElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add(new ValidationError("definition.edges", ValidationCodes.BadFormat,
                    "Le champ edges doit être une liste de liens { \"from\": ..., \"to\": ... }."));
                return;
            }

            var edgeIndex = 0;
            foreach (var edge in edgesElement.EnumerateArray())
            {
                if (CheckEdge(edge, $"definition.edges[{edgeIndex}]", nodes, errors) is { } valid)
                {
                    edges.Add((edgeIndex, valid.From, valid.To));
                }
                edgeIndex++;
            }
        }

        // Structure: no cycle, every node reachable from the trigger. Only on valid ids and edges,
        // so a typo in one edge does not also report every node behind it.
        if (CheckAcyclic(nodes, edges, errors) && hasTrigger)
        {
            CheckReachable(nodes, edges, errors);
        }
    }

    // Returns the node id when the node is usable for the edge checks.
    private string? CheckGraphNode(JsonElement node, string path, List<string> ids, List<ValidationError> errors)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                "Chaque nœud doit être un objet avec un id, un type et des params."));
            return null;
        }

        var countBefore = ids.Count;
        var paramsOk = CheckIdAndParams(node, path, ids, errors);
        var id = ids.Count > countBefore ? ids[^1] : null;

        if (!node.TryGetProperty("type", out var typeElement) || typeElement.ValueKind != JsonValueKind.String
            || typeElement.GetString() is not { Length: > 0 } type)
        {
            errors.Add(new ValidationError(path + ".type", ValidationCodes.MissingField,
                "Chaque nœud doit avoir un type : choisissez un type publié dans about.json."));
            return id;
        }

        if (!paramsOk)
        {
            return id;
        }

        var parameters = node.GetProperty("params");
        if (id == WorkflowDefinition.TriggerId)
        {
            if (type == WorkflowDefinition.ConditionType)
            {
                errors.Add(new ValidationError(path + ".type", ValidationCodes.NotAllowed,
                    "Le déclencheur doit être une action, pas une condition."));
                return id;
            }
            CheckRegisteredNode(type, parameters, path, NodeKind.Trigger, errors);
        }
        else if (type == WorkflowDefinition.ConditionType)
        {
            CheckConditionParams(parameters, path + ".params", errors);
        }
        else
        {
            CheckRegisteredNode(type, parameters, path, NodeKind.Reaction, errors);
        }
        return id;
    }

    private static (string From, string To)? CheckEdge(JsonElement edge, string path, Dictionary<string, GraphNode> nodes, List<ValidationError> errors)
    {
        if (edge.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                "Chaque lien doit être un objet { \"from\": ..., \"to\": ... }."));
            return null;
        }

        var from = EdgeEnd(edge, "from", path, nodes, errors);
        var to = EdgeEnd(edge, "to", path, nodes, errors);
        var ok = from is not null && to is not null;

        if (to?.Id == WorkflowDefinition.TriggerId)
        {
            errors.Add(new ValidationError(path + ".to", ValidationCodes.NotAllowed,
                "Aucun lien ne peut arriver sur le déclencheur : il démarre toujours le workflow."));
            ok = false;
        }
        if (from is not null && to is not null && from.Id == to.Id)
        {
            errors.Add(new ValidationError(path + ".to", ValidationCodes.NotAllowed,
                $"Un lien ne peut pas relier le nœud '{from.Id}' à lui-même."));
            ok = false;
        }

        var hasBranch = edge.TryGetProperty("branch", out var branch) && branch.ValueKind != JsonValueKind.Null;
        if (from is { IsCondition: true })
        {
            if (!hasBranch)
            {
                errors.Add(new ValidationError(path + ".branch", ValidationCodes.MissingField,
                    $"Un lien qui part de la condition '{from.Id}' doit indiquer sa branche : \"then\" ou \"else\"."));
            }
            else if (branch.ValueKind != JsonValueKind.String || branch.GetString() is not ("then" or "else"))
            {
                errors.Add(new ValidationError(path + ".branch", ValidationCodes.NotAllowed,
                    "La branche d'un lien doit valoir \"then\" ou \"else\"."));
            }
        }
        else if (from is not null && hasBranch)
        {
            errors.Add(new ValidationError(path + ".branch", ValidationCodes.NotAllowed,
                $"Seul un lien qui part d'une condition porte une branche ; '{from.Id}' n'en est pas une."));
        }

        return ok ? (from!.Id, to!.Id) : null;
    }

    private static GraphNode? EdgeEnd(JsonElement edge, string name, string path, Dictionary<string, GraphNode> nodes, List<ValidationError> errors)
    {
        if (!edge.TryGetProperty(name, out var end) || end.ValueKind == JsonValueKind.Null)
        {
            errors.Add(new ValidationError($"{path}.{name}", ValidationCodes.MissingField,
                $"Chaque lien doit avoir un champ {name} : l'identifiant d'un nœud."));
            return null;
        }
        if (end.ValueKind != JsonValueKind.String || !nodes.TryGetValue(end.GetString()!, out var node))
        {
            errors.Add(new ValidationError($"{path}.{name}", ValidationCodes.NotAllowed,
                $"Le lien désigne le nœud '{end}', qui n'existe pas dans ce workflow."));
            return null;
        }
        return node;
    }

    // Kahn's algorithm. Returns false (and reports one edge of a cycle) when the graph loops.
    private static bool CheckAcyclic(Dictionary<string, GraphNode> nodes, List<(int Index, string From, string To)> edges, List<ValidationError> errors)
    {
        var indegree = nodes.Keys.ToDictionary(id => id, _ => 0);
        foreach (var edge in edges)
        {
            indegree[edge.To]++;
        }

        var ready = new Queue<string>(indegree.Where(p => p.Value == 0).Select(p => p.Key));
        var done = new HashSet<string>();
        while (ready.TryDequeue(out var id))
        {
            done.Add(id);
            foreach (var edge in edges.Where(e => e.From == id))
            {
                if (--indegree[edge.To] == 0)
                {
                    ready.Enqueue(edge.To);
                }
            }
        }

        if (done.Count == nodes.Count)
        {
            return true;
        }

        var looping = edges.First(e => !done.Contains(e.From) && !done.Contains(e.To));
        var members = nodes.Keys.Where(id => !done.Contains(id)).Select(id => $"'{id}'");
        errors.Add(new ValidationError($"definition.edges[{looping.Index}]", ValidationCodes.NotAllowed,
            $"Les liens forment une boucle entre {string.Join(", ", members)} : un workflow ne peut pas revenir sur un nœud déjà passé."));
        return false;
    }

    private static void CheckReachable(Dictionary<string, GraphNode> nodes, List<(int Index, string From, string To)> edges, List<ValidationError> errors)
    {
        var reached = new HashSet<string> { WorkflowDefinition.TriggerId };
        var queue = new Queue<string>(reached);
        while (queue.TryDequeue(out var id))
        {
            foreach (var edge in edges.Where(e => e.From == id && reached.Add(e.To)))
            {
                queue.Enqueue(edge.To);
            }
        }

        foreach (var node in nodes.Values.Where(n => !reached.Contains(n.Id)).OrderBy(n => n.Index))
        {
            errors.Add(new ValidationError($"definition.nodes[{node.Index}]", ValidationCodes.NotAllowed,
                $"Le nœud '{node.Id}' n'est relié au déclencheur par aucun chemin : ajoutez un lien qui mène à lui, ou supprimez-le."));
        }
    }

    // ---------- shared ----------

    // A registered trigger or reaction: known type, right kind, its own params rules.
    private void CheckRegisteredNode(string type, JsonElement parameters, string path, NodeKind kind, List<ValidationError> errors)
    {
        var nodeType = registry.Find(type);
        if (nodeType == null)
        {
            errors.Add(new ValidationError(path + ".type", ValidationCodes.UnknownNodeType,
                $"Le type de nœud '{type}' n'existe pas : choisissez un type publié dans about.json."));
            return;
        }
        if (nodeType.Kind != kind)
        {
            var message = kind == NodeKind.Trigger
                ? $"'{type}' n'est pas une action : le déclencheur doit être une action."
                : $"'{type}' est une action : seul le nœud 'trigger' peut être une action.";
            errors.Add(new ValidationError(path + ".type", ValidationCodes.NotAllowed, message));
            return;
        }

        // Each node checks its own params ([Required], [Range]...).
        foreach (var error in nodeType.Validate(parameters))
        {
            // A param like "{{ trigger.title }}" only gets its real value when the workflow runs,
            // so it can't be checked now (the node checks it again at run time).
            if (error.Path != "" && parameters.TryGetProperty(error.Path, out var value) && value.ToString().Contains("{{"))
            {
                continue;
            }
            var errorPath = error.Path == "" ? path + ".params" : $"{path}.params.{error.Path}";
            errors.Add(new ValidationError(errorPath, error.Code, error.Message));
        }
    }

    // core.condition params: one rule { left, operator, right? }, a list { match, rules: [...] },
    // or JavaScript { mode: "code", expression }.
    private static void CheckConditionParams(JsonElement parameters, string path, List<ValidationError> errors)
    {
        var mode = parameters.TryGetProperty("mode", out var modeElement) && modeElement.ValueKind != JsonValueKind.Null
            ? modeElement.ToString()
            : null;
        if (mode is not null && !WorkflowDefinition.ConditionModes.Contains(mode))
        {
            errors.Add(new ValidationError(path + ".mode", ValidationCodes.NotAllowed,
                "Le champ mode doit valoir \"rules\" ou \"code\"."));
            return;
        }

        if (mode == "code")
        {
            if (!parameters.TryGetProperty("expression", out var expression) || expression.ValueKind == JsonValueKind.Null)
            {
                errors.Add(new ValidationError(path + ".expression", ValidationCodes.MissingField,
                    "Une condition en code a besoin d'une expression JavaScript, par exemple trigger.title.length > 10."));
            }
            else if (expression.ValueKind != JsonValueKind.String)
            {
                errors.Add(new ValidationError(path + ".expression", ValidationCodes.InvalidJson,
                    "L'expression doit être un texte."));
            }
            else if (string.IsNullOrWhiteSpace(expression.GetString()))
            {
                errors.Add(new ValidationError(path + ".expression", ValidationCodes.EmptyValue,
                    "L'expression ne peut pas être vide."));
            }
            else if (expression.GetString()!.Length > MaxExpressionLength)
            {
                errors.Add(new ValidationError(path + ".expression", ValidationCodes.OutOfRange,
                    $"L'expression ne doit pas dépasser {MaxExpressionLength} caractères."));
            }
            return;
        }

        if (parameters.TryGetProperty("rules", out var rules) && rules.ValueKind != JsonValueKind.Null)
        {
            if (parameters.TryGetProperty("match", out var match) && match.ValueKind != JsonValueKind.Null
                && match.ToString() is not ("all" or "any"))
            {
                errors.Add(new ValidationError(path + ".match", ValidationCodes.NotAllowed,
                    "Le champ match doit valoir \"all\" (toutes les règles) ou \"any\" (au moins une)."));
            }
            if (rules.ValueKind != JsonValueKind.Array)
            {
                errors.Add(new ValidationError(path + ".rules", ValidationCodes.BadFormat,
                    "Le champ rules doit être une liste de règles { left, operator, right }."));
                return;
            }
            var count = rules.GetArrayLength();
            if (count == 0)
            {
                errors.Add(new ValidationError(path + ".rules", ValidationCodes.EmptyValue,
                    "Ajoutez au moins une règle à la condition."));
                return;
            }
            if (count > MaxRules)
            {
                errors.Add(new ValidationError(path + ".rules", ValidationCodes.OutOfRange,
                    $"Une condition ne peut pas contenir plus de {MaxRules} règles."));
                return;
            }
            var i = 0;
            foreach (var rule in rules.EnumerateArray())
            {
                CheckRule(rule, $"{path}.rules[{i}]", errors);
                i++;
            }
            return;
        }

        if (mode == "rules")
        {
            errors.Add(new ValidationError(path + ".rules", ValidationCodes.MissingField,
                "Une condition en mode rules a besoin d'une liste rules."));
            return;
        }

        CheckRule(parameters, path, errors);
    }

    private static void CheckRule(JsonElement rule, string path, List<ValidationError> errors)
    {
        if (rule.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path, ValidationCodes.BadFormat,
                "Chaque règle doit être un objet { left, operator, right }."));
            return;
        }

        if (!rule.TryGetProperty("left", out var left) || left.ValueKind == JsonValueKind.Null)
        {
            errors.Add(new ValidationError(path + ".left", ValidationCodes.MissingField,
                "Le champ left est obligatoire : la valeur à tester, par exemple '{{ trigger.title }}'."));
        }
        else if (left.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add(new ValidationError(path + ".left", ValidationCodes.InvalidJson,
                "Le champ left doit être un texte (avec des références {{ nœud.clé }}), un nombre ou un booléen."));
        }
        else if (left.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(left.GetString()))
        {
            errors.Add(new ValidationError(path + ".left", ValidationCodes.EmptyValue,
                "Le champ left ne peut pas être vide : indiquez une référence, par exemple '{{ trigger.title }}'."));
        }

        var op = rule.TryGetProperty("operator", out var opElement) ? opElement.ToString() : "";
        if (!WorkflowDefinition.ConditionOperators.Contains(op))
        {
            errors.Add(new ValidationError(path + ".operator", ValidationCodes.NotAllowed,
                "Le champ operator doit valoir l'une de ces valeurs : " + string.Join(", ", WorkflowDefinition.ConditionOperators) + "."));
        }
        else if (!WorkflowDefinition.TakesNoRight(op))
        {
            if (!rule.TryGetProperty("right", out var right) || right.ValueKind == JsonValueKind.Null)
            {
                errors.Add(new ValidationError(path + ".right", ValidationCodes.MissingField,
                    $"L'opérateur '{op}' a besoin d'une valeur de comparaison : ajoutez le champ right."));
            }
            else if (right.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
            {
                errors.Add(new ValidationError(path + ".right", ValidationCodes.InvalidJson,
                    "Le champ right doit être un texte, un nombre ou un booléen."));
            }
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
                "Chaque nœud doit avoir un identifiant : ajoutez le champ id."));
        }
        else if (id.ValueKind != JsonValueKind.String)
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.BadFormat,
                "L'identifiant d'un nœud doit être un texte, par exemple \"send_mail\"."));
        }
        else if (id.ToString() == "")
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.EmptyValue,
                "L'identifiant d'un nœud ne peut pas être vide."));
        }
        else if (!NodeId().IsMatch(id.ToString()))
        {
            errors.Add(new ValidationError(path + ".id", ValidationCodes.BadFormat,
                "L'identifiant d'un nœud contient de 1 à 32 lettres minuscules, chiffres ou '_', et commence par une lettre."));
        }
        else if (ids.Contains(id.ToString()))
        {
            // The engine saves one run step per node id, so two nodes can't share one.
            errors.Add(new ValidationError(path + ".id", ValidationCodes.DuplicateNodeId,
                $"L'identifiant '{id}' est déjà utilisé par un autre nœud : choisissez-en un autre."));
        }
        else
        {
            ids.Add(id.ToString());
        }

        if (!node.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ValidationError(path + ".params", ValidationCodes.InvalidParams,
                "Le champ params doit être un objet (il peut être vide : {})."));
            return false;
        }
        return true;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$")]
    private static partial Regex NodeId();
}
