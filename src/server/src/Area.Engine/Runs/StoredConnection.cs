using Area.Abstractions;
using Area.Core.Registry;
using Area.Infrastructure.OAuth;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Engine.Runs;

/// <summary>
/// The connection a node gets: the user's stored account for the node's service, refreshed when it
/// is about to expire. Each call reads through its own scope, so a refresh is committed on its own
/// and not inside the transaction that holds the run. The OAuth errors become the node exceptions
/// the engine and the connectors already handle: no account is a permanent not_connected, as before.
/// </summary>
public sealed class StoredConnection(IServiceScopeFactory scopes, Guid userId, string serviceId) : IConnectionAccessor
{
    /// <summary>
    /// The connection of a node's service: the stored account of <see cref="ServiceInfo.ConnectionServiceId"/>
    /// when the service borrows another one's (google_* use "gmail"), its own otherwise.
    /// </summary>
    public static StoredConnection For(IServiceScopeFactory scopes, INodeRegistry registry, Guid userId, string serviceId) =>
        new(scopes, userId, ConnectionServiceOf(registry, serviceId));

    public static string ConnectionServiceOf(INodeRegistry registry, string serviceId) =>
        registry.Services.FirstOrDefault(s => s.Id == serviceId)?.ConnectionServiceId is { Length: > 0 } shared
            ? shared
            : serviceId;

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetService<ConnectionTokens>() ?? throw NotConnected();
        try
        {
            return await tokens.GetValidAccessTokenAsync(userId, serviceId, ct);
        }
        catch (ConnectionMissingException)
        {
            throw NotConnected();
        }
        catch (ReconnectRequiredException)
        {
            throw new PermanentNodeException("reconnect_required", $"The {serviceId} account must be connected again.");
        }
        catch (OAuthTransientException e)
        {
            throw new TransientNodeException(e.Message);
        }
        catch (OAuthException e)
        {
            throw new PermanentNodeException("connection_refused", e.Message);
        }
    }

    private PermanentNodeException NotConnected() =>
        new("not_connected", $"No {serviceId} account is connected.");
}
