using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class RandomService
{
    public static IServiceCollection AddRandomService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("random", "Aléatoire", AuthKind.None)
        {
            Category = ServiceCategories.Utility,
            Color = "#A855F7",
            Icon = null,
            Description = "Tire un nombre, un élément d'une liste ou un identifiant unique au hasard.",
        });
        services.AddNode<RandomNumberReaction>();
        services.AddNode<RandomPickReaction>();
        return services.AddNode<RandomUuidReaction>();
    }
}

public sealed record RandomNumberParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(-1_000_000_000L, 1_000_000_000L, ErrorMessage = ValidationMessages.Range), Description("Valeur minimale (incluse)"), DefaultValue(1)] long Min,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(-1_000_000_000L, 1_000_000_000L, ErrorMessage = ValidationMessages.Range), Description("Valeur maximale (incluse)"), DefaultValue(100)] long Max);

public sealed record RandomNumberOutput([property: Description("Nombre tiré au hasard")] long Value);

public sealed class RandomNumberReaction : Reaction<RandomNumberParams, RandomNumberOutput>
{
    public override string Type => "random.number";

    public override string Description => "Tire un entier au hasard entre deux bornes.";

    protected override Task<RandomNumberOutput> ExecuteAsync(RandomNumberParams p, ReactionContext ctx, CancellationToken ct)
    {
        if (p.Min > p.Max)
        {
            throw new PermanentNodeException(ValidationCodes.OutOfRange, "min must not be greater than max.");
        }
        return Task.FromResult(new RandomNumberOutput(Random.Shared.NextInt64(p.Min, p.Max + 1)));
    }
}

public sealed record RandomPickParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Éléments séparés par des virgules"), Display(Prompt = "pizza, sushi, tacos")] string Items);

public sealed record RandomPickOutput([property: Description("Élément tiré au hasard")] string Item);

public sealed class RandomPickReaction : Reaction<RandomPickParams, RandomPickOutput>
{
    public override string Type => "random.pick";

    public override string Description => "Choisit un élément au hasard dans une liste.";

    protected override Task<RandomPickOutput> ExecuteAsync(RandomPickParams p, ReactionContext ctx, CancellationToken ct)
    {
        var items = p.Items.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (items.Length == 0)
        {
            throw new PermanentNodeException(ValidationCodes.EmptyValue, "The list has no item.");
        }
        return Task.FromResult(new RandomPickOutput(items[Random.Shared.Next(items.Length)]));
    }
}

public sealed record RandomUuidOutput([property: Description("Identifiant unique (UUID v4)")] string Value);

public sealed class RandomUuidReaction : Reaction<NoParams, RandomUuidOutput>
{
    public override string Type => "random.uuid";

    public override string Description => "Génère un identifiant unique.";

    protected override Task<RandomUuidOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct) =>
        Task.FromResult(new RandomUuidOutput(Guid.NewGuid().ToString()));
}
