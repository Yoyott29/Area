using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Core.Registry;

namespace Area.Engine.Tests;

/// <summary>A trigger whose whole behaviour the test chooses: what it returns, or what it throws.</summary>
public sealed class FakeTrigger(string type, Func<TriggerContext, CancellationToken, Task<PollResult>> poll) : ITriggerNode
{
    /// <summary>The contexts the worker came with, so a test can prove a connector was not called.</summary>
    public List<TriggerContext> Calls { get; } = [];

    public string Type => type;

    public string ServiceId => type.Split('.', 2)[0];

    public NodeKind Kind => NodeKind.Trigger;

    public string Description => "A trigger the test controls.";

    public Type ParametersType => typeof(JsonElement);

    public Type OutputType => typeof(JsonElement);

    public TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

    public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct)
    {
        Calls.Add(ctx);
        return poll(ctx, ct);
    }
}

/// <summary>A reaction whose behaviour the test chooses; it keeps the contexts it was called with.</summary>
public sealed class FakeReaction(string type, Func<ReactionContext, JsonObject> execute) : IReactionNode
{
    public List<ReactionContext> Calls { get; } = [];

    public string Type => type;

    public string ServiceId => type.Split('.', 2)[0];

    public NodeKind Kind => NodeKind.Reaction;

    public string Description => "A reaction the test controls.";

    public Type ParametersType => typeof(JsonElement);

    public Type OutputType => typeof(JsonElement);

    public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => [];

    public Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
    {
        Calls.Add(ctx);
        return Task.FromResult(execute(ctx));
    }
}

/// <summary>The connector catalogue, reduced to the node types one test registers.</summary>
public sealed class FakeRegistry(params INodeType[] nodes) : INodeRegistry
{
    public IReadOnlyList<ServiceInfo> Services => [];

    public IReadOnlyList<INodeType> Nodes => nodes;

    public INodeType? Find(string type) => nodes.FirstOrDefault(node => node.Type == type);

    public IEnumerable<INodeType> NodesOf(string serviceId, NodeKind kind) =>
        nodes.Where(node => node.ServiceId == serviceId && node.Kind == kind);
}
