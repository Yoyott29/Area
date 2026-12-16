using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;

namespace Area.Connectors.Logic;

public sealed record CodeParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(20000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        DataType("code"),
        Description("Corps d'une fonction JavaScript. Chaque sortie précédente est une variable nommée par l'id du nœud (trigger, ...), $input réunit les sorties des nœuds parents. Terminez par return { ... }.")]
    string Code);

/// <summary>What about.json lists; the real output is whatever object the code returns, plus logs.</summary>
public sealed record CodeOutput(
    [property: Description("Valeur renvoyée quand ce n'est pas un objet ; un objet renvoyé publie directement ses propres clés")] JsonElement? Result,
    [property: Description("Lignes écrites avec console.log")] IReadOnlyList<string> Logs);

/// <summary>
/// Runs a JavaScript snippet in the sandbox. Not a <see cref="Reaction{TParams,TOutput}"/>: its output
/// is the object the code returns, whose keys no record can declare.
/// </summary>
public sealed class CodeReaction : NodeBase<CodeParams, CodeOutput>, IReactionNode
{
    public override string Type => "core.code";

    public override NodeKind Kind => NodeKind.Reaction;

    public override string Description => "Exécute du code JavaScript sur les données des nœuds précédents et publie l'objet renvoyé.";

    public Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
    {
        var parameters = Bind(ctx.Parameters);
        var result = JsSandbox.Run(parameters.Code, ctx.Outputs, ct: ct);
        var output = result.Output;
        if (!output.ContainsKey("logs"))
        {
            output["logs"] = new JsonArray(result.Logs.Select(l => (JsonNode?)JsonValue.Create(l)).ToArray());
        }
        return Task.FromResult(output);
    }
}
