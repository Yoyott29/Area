using System.Text.Json;

namespace Area.Abstractions;

public sealed record TriggerContext(
    Guid AreaId,
    Guid UserId,
    JsonElement Parameters,
    JsonElement? Cursor,
    IConnectionAccessor Connection);

/// <param name="NextCursor">Stored by the engine and given back at the next poll.</param>
public sealed record PollResult(IReadOnlyList<TriggerEvent> Events, JsonElement? NextCursor);

/// <param name="Key">Unique per occurrence; the engine uses it so that an event never fires twice.</param>
public sealed record TriggerEvent(string Key, object Output);

public sealed record ReactionContext(
    Guid UserId,
    string IdempotencyKey,
    JsonElement Parameters,
    IConnectionAccessor Connection);

/// <summary>Gives a node the user's credentials for its service. Implemented by the infrastructure.</summary>
public interface IConnectionAccessor
{
    Task<string> GetAccessTokenAsync(CancellationToken ct);
}

/// <summary>
/// Declared by a connector whose nodes run on a deployment-wide credential (an environment token) for a user
/// who has not connected the service, so the connection status can say which credential the nodes use.
/// </summary>
public sealed record DeploymentCredential(string ServiceId);
