using System.Text.Json;
using System.Text.Json.Nodes;

namespace Area.Abstractions;

public enum NodeKind { Trigger, Reaction }

public enum AuthKind { None, OAuth2, WebhookUrl }

/// <summary>A service (GitHub, Discord, Timer...). Its id prefixes every node type of the service.</summary>
public sealed record ServiceInfo(string Id, string DisplayName, AuthKind Auth);

/// <summary>
/// A save-time validation error. Path is the snake_case parameter name ("" for the whole object).
/// Code is one of <see cref="ValidationCodes"/>: stable, never translated, the part a client reacts to.
/// Message is the French sentence for the API's own readers. Params holds the values of that sentence
/// (keys of <see cref="ValidationParams"/>), so that a client can say it again in its own language.
/// </summary>
public sealed record ValidationError(
    string Path, string Code, string Message, IReadOnlyDictionary<string, string>? Params = null);

/// <summary>Common contract of every action and reaction: description and validation. Engine-agnostic.</summary>
public interface INodeType
{
    /// <summary>"service.name", stable, never renamed (stored in workflows).</summary>
    string Type { get; }

    /// <summary>Prefix of <see cref="Type"/>; must match a registered <see cref="ServiceInfo"/>.</summary>
    string ServiceId { get; }

    NodeKind Kind { get; }

    string Description { get; }

    /// <summary>Record describing the parameters; its JSON Schema is published in about.json.</summary>
    Type ParametersType { get; }

    /// <summary>Record describing the published keys (usable as {{ references }}).</summary>
    Type OutputType { get; }

    IReadOnlyList<ValidationError> Validate(JsonElement parameters);
}

/// <summary>An action: polled by the hook scheduler, returns the new events.</summary>
public interface ITriggerNode : INodeType
{
    TimeSpan DefaultPollInterval { get; }

    Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct);
}

/// <summary>A reaction: executed by the run worker, returns its output.</summary>
public interface IReactionNode : INodeType
{
    Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct);
}
