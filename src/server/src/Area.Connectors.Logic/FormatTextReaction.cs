using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Logic;

public sealed record FormatTextParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(10000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        DataType(DataType.MultilineText),
        Description("Texte à produire ; les références {{ nœud.clé }} sont remplacées par leurs valeurs")] string Template);

public sealed record FormatTextOutput(
    [property: Description("Texte obtenu, références remplacées")] string Text);

/// <summary>Builds a text from earlier outputs; the engine has already resolved the references.</summary>
public sealed class FormatTextReaction : Reaction<FormatTextParams, FormatTextOutput>
{
    public override string Type => "core.format_text";

    public override string Description => "Compose un texte à partir des données des nœuds précédents.";

    protected override Task<FormatTextOutput> ExecuteAsync(FormatTextParams parameters, ReactionContext ctx, CancellationToken ct) =>
        Task.FromResult(new FormatTextOutput(parameters.Template));
}
