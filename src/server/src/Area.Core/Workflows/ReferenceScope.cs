using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Area.Core.Catalog;

namespace Area.Core.Workflows;

/// <summary>
/// What a node may read with {{ node_id.key }}: the outputs declared in about.json by the nodes that run
/// before it on its path. The engine only keeps the outputs of the trigger and of the reactions that ran,
/// so a reference to anything else could never be resolved and is refused at save.
/// </summary>
internal sealed class ReferenceScope
{
    // Above this many, the accepted references are not listed in the message.
    private const int MaxListed = 8;

    // A null list is a node whose type is not registered: that error is already reported, its keys are not checked.
    private readonly Dictionary<string, IReadOnlyList<OutputDoc>?> nodes;

    public ReferenceScope()
        : this([])
    {
    }

    private ReferenceScope(Dictionary<string, IReadOnlyList<OutputDoc>?> nodes) => this.nodes = nodes;

    /// <summary>A copy for one branch of the condition: what one branch adds stays invisible to the other.</summary>
    public ReferenceScope Branch() => new(new Dictionary<string, IReadOnlyList<OutputDoc>?>(nodes));

    /// <summary>Makes the outputs of a node readable by the nodes that follow it.</summary>
    public void Add(JsonElement node, IReadOnlyList<OutputDoc>? outputs)
    {
        if (node.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() != "")
        {
            // A duplicate id is reported elsewhere; the first node keeps the name.
            nodes.TryAdd(id.GetString()!, outputs);
        }
    }

    /// <summary>Checks every reference written in a param value, including inside nested objects and lists.</summary>
    public void CheckValue(JsonElement value, string path, List<ValidationError> errors)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                {
                    CheckValue(property.Value, $"{path}.{property.Name}", errors);
                }
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    CheckValue(item, $"{path}[{index}]", errors);
                    index++;
                }
                break;
            case JsonValueKind.String:
                CheckText(value.GetString()!, path, errors);
                break;
        }
    }

    public void CheckText(string text, string path, List<ValidationError> errors)
    {
        var start = text.IndexOf("{{", StringComparison.Ordinal);
        while (start >= 0)
        {
            var end = text.IndexOf("}}", start + 2, StringComparison.Ordinal);
            var written = end < 0 ? text[start..] : text[start..(end + 2)];

            // At run time a badly written reference is not replaced: the user would get the braces as text.
            if (!ReferenceSyntax.IsSingle(written))
            {
                errors.Add(new ValidationError(path, ValidationCodes.InvalidReference,
                    "La référence '" + written + "' est mal écrite : indiquez l'identifiant d'un nœud puis une clé, "
                        + "par exemple '{{ trigger.title }}'."));
            }
            else if (Resolve(ReferenceSyntax.Reference().Match(written)) is { } message)
            {
                errors.Add(new ValidationError(path, ValidationCodes.UnknownReference, message));
            }

            if (end < 0)
            {
                return;
            }
            start = text.IndexOf("{{", end + 2, StringComparison.Ordinal);
        }
    }

    // Walks the keys along the declared types. Returns null when the reference is readable,
    // otherwise the French message naming the first path that the declaration does not have.
    private string? Resolve(Match reference)
    {
        var nodeId = reference.Groups["node"].Value;
        if (!nodes.TryGetValue(nodeId, out var outputs))
        {
            return $"La référence '{reference.Value}' lit le nœud '{nodeId}', qui ne s'exécute pas avant celui-ci "
                + "sur ce chemin." + Accepted(nodes.Keys);
        }
        if (outputs is null)
        {
            return null;
        }

        var path = nodeId;
        string? type = null;
        foreach (Capture key in reference.Groups["key"].Captures)
        {
            path += "." + key.Value;
            type = type switch
            {
                null => outputs.FirstOrDefault(o => o.Key == key.Value)?.Type,
                // An object the catalogue does not detail: any key below it may be produced.
                "object" => "object",
                _ when type.StartsWith("array<") && key.Value.All(char.IsAsciiDigit) => type["array<".Length..^1],
                _ => null,
            };
            if (type is null)
            {
                return $"La référence '{reference.Value}' lit '{path}', que le nœud '{nodeId}' ne produit pas."
                    + Accepted([nodeId]);
            }
        }
        return null;
    }

    // The references the declaration allows from these nodes, when they are few enough to be read in a message.
    private string Accepted(IEnumerable<string> nodeIds)
    {
        var paths = nodeIds
            .SelectMany(id => (nodes[id] ?? []).Select(output => $"{id}.{output.Key}"))
            .ToList();
        return paths.Count switch
        {
            0 => " Aucune donnée n'est disponible à cet endroit.",
            <= MaxListed => " Références acceptées ici : " + string.Join(", ", paths) + ".",
            _ => "",
        };
    }
}
