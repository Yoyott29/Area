using System.Text.Json;

namespace Area.Abstractions;

public sealed record TriggerContext(
    Guid AreaId,
    Guid UserId,
    JsonElement Parameters,
    JsonElement? Cursor,
    IConnectionAccessor Connection)
{
    /// <summary>True for a run the user started by hand ("Run now" / "Test"): a trigger may then return
    /// its latest item even when it is not new, so the workflow can be tried at once.</summary>
    public bool Manual { get; init; }
}

/// <param name="NextCursor">Stored by the engine and given back at the next poll.</param>
public sealed record PollResult(IReadOnlyList<TriggerEvent> Events, JsonElement? NextCursor);

/// <param name="Key">Unique per occurrence; the engine uses it so that an event never fires twice.</param>
public sealed record TriggerEvent(string Key, object Output);

public sealed record ReactionContext(
    Guid UserId,
    string IdempotencyKey,
    JsonElement Parameters,
    IConnectionAccessor Connection)
{
    /// <summary>
    /// Outputs of every node that already ran in this run, by node id ("trigger" included). Most nodes
    /// only read their resolved <see cref="Parameters"/>; core.code reads these as its variables.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement> Outputs { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>The area (workflow) this run belongs to.</summary>
    public Guid AreaId { get; init; }
}

/// <summary>Gives a node the user's credentials for its service. Implemented by the infrastructure.</summary>
public interface IConnectionAccessor
{
    Task<string> GetAccessTokenAsync(CancellationToken ct);
}
