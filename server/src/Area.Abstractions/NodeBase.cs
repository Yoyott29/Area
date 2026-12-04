using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Area.Abstractions;

/// <summary>
/// Typed base of every node: turns the JSON parameters into <typeparamref name="TParams"/>
/// and checks its DataAnnotations ([Required], [Range], [RegularExpression]...).
/// </summary>
public abstract class NodeBase<TParams, TOutput> : INodeType
    where TParams : class
    where TOutput : class
{
    public abstract string Type { get; }

    public string ServiceId => Type.Split('.')[0];

    public abstract NodeKind Kind { get; }

    public abstract string Description { get; }

    public Type ParametersType => typeof(TParams);

    public Type OutputType => typeof(TOutput);

    public IReadOnlyList<ValidationError> Validate(JsonElement parameters) => Validate(parameters, out _);

    /// <summary>Parses and validates the parameters at run time (after {{ references }} are resolved).</summary>
    protected TParams Bind(JsonElement parameters)
    {
        var errors = Validate(parameters, out var bound);
        if (errors.Count > 0)
        {
            var details = string.Join("; ", errors.Select(e => $"{e.Path}: {e.Message}"));
            throw new PermanentNodeException("invalid_params", details);
        }
        return bound!;
    }

    private static List<ValidationError> Validate(JsonElement parameters, out TParams? bound)
    {
        bound = null;
        try
        {
            bound = parameters.Deserialize<TParams>(NodeJson.Options);
        }
        catch (JsonException e)
        {
            return [new ValidationError(e.Path?.TrimStart('$', '.') ?? "", e.Message)];
        }
        if (bound is null)
        {
            return [new ValidationError("", "Parameters are required.")];
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(bound, new ValidationContext(bound), results, validateAllProperties: true);
        return results
            .Select(r => new ValidationError(
                NodeJson.ToKey(r.MemberNames.FirstOrDefault() ?? ""),
                r.ErrorMessage ?? "Invalid value."))
            .ToList();
    }
}

/// <summary>Base class of an action. Implement <see cref="PollAsync(TParams, TriggerContext, CancellationToken)"/>.</summary>
public abstract class Trigger<TParams, TOutput> : NodeBase<TParams, TOutput>, ITriggerNode
    where TParams : class
    where TOutput : class
{
    public sealed override NodeKind Kind => NodeKind.Trigger;

    public virtual TimeSpan DefaultPollInterval => TimeSpan.FromSeconds(60);

    public Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct) =>
        PollAsync(Bind(ctx.Parameters), ctx, ct);

    protected abstract Task<PollResult> PollAsync(TParams parameters, TriggerContext ctx, CancellationToken ct);

    /// <summary>Builds an event whose output is guaranteed to match the declared <typeparamref name="TOutput"/>.</summary>
    protected static TriggerEvent Event(string key, TOutput output) => new(key, output);
}

/// <summary>Base class of a reaction. Implement <see cref="ExecuteAsync(TParams, ReactionContext, CancellationToken)"/>.</summary>
public abstract class Reaction<TParams, TOutput> : NodeBase<TParams, TOutput>, IReactionNode
    where TParams : class
    where TOutput : class
{
    public sealed override NodeKind Kind => NodeKind.Reaction;

    public async Task<System.Text.Json.Nodes.JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct)
    {
        var output = await ExecuteAsync(Bind(ctx.Parameters), ctx, ct);
        return JsonSerializer.SerializeToNode(output, NodeJson.Options)!.AsObject();
    }

    protected abstract Task<TOutput> ExecuteAsync(TParams parameters, ReactionContext ctx, CancellationToken ct);
}
