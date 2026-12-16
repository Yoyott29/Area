using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Logic;

public sealed record DelayParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, 10, ErrorMessage = ValidationMessages.Range),
        Description("Durée de la pause, en secondes (de 1 à 10)")] int Seconds);

public sealed record DelayOutput(
    [property: Description("Secondes attendues")] int Seconds);

/// <summary>Waits a few seconds before the next nodes run.</summary>
public sealed class DelayReaction(TimeProvider clock) : Reaction<DelayParams, DelayOutput>
{
    public override string Type => "core.delay";

    public override string Description => "Attend quelques secondes avant de passer aux nœuds suivants.";

    protected override async Task<DelayOutput> ExecuteAsync(DelayParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(parameters.Seconds), clock, ct);
        return new DelayOutput(parameters.Seconds);
    }
}
