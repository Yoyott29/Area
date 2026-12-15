using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Core.Tests;

public sealed record EchoParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(20, ErrorMessage = ValidationMessages.MaxLength), Description("Text to echo")] string Text,
    [property: RegularExpression("^[a-z]+$", ErrorMessage = "Le champ {0} ne doit contenir que des lettres minuscules.")] string? Tag);

public sealed record EchoOutput(
    [property: Description("The echoed text")] string EchoedText,
    string[] Labels);

public sealed class EchoReaction(string type = "fake.echo") : Reaction<EchoParams, EchoOutput>
{
    public override string Type => type;

    public override string Description => "Echoes its text.";

    protected override Task<EchoOutput> ExecuteAsync(EchoParams parameters, ReactionContext ctx, CancellationToken ct) =>
        Task.FromResult(new EchoOutput(parameters.Text, ["a"]));
}

public sealed record TickParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, 60, ErrorMessage = ValidationMessages.Range)] int Every);

public sealed record TickOutput(string Title, TickSource Source);

public sealed record TickSource(string Name);

public sealed class TickTrigger : Trigger<TickParams, TickOutput>
{
    public override string Type => "fake.tick";

    public override string Description => "Fires on every tick.";

    protected override Task<PollResult> PollAsync(TickParams parameters, TriggerContext ctx, CancellationToken ct) =>
        Task.FromResult(new PollResult([], NextCursor: null));
}

public sealed class NoConnection : IConnectionAccessor
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct) => throw new InvalidOperationException("No connection.");
}
