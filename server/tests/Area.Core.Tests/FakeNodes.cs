using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Core.Tests;

public sealed record EchoParams(
    [property: Required, StringLength(20), Description("Text to echo")] string Text,
    [property: RegularExpression("^[a-z]+$")] string? Tag);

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

public sealed class NoConnection : IConnectionAccessor
{
    public Task<string> GetAccessTokenAsync(CancellationToken ct) => throw new InvalidOperationException("No connection.");
}
