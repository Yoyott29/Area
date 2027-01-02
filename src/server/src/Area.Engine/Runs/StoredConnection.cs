using Area.Abstractions;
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
        catch (ReconnectRequiredException e)
        {
            // The message carries the cause: a refused refresh and an unreadable blob are not the same sentence.
            throw new PermanentNodeException("reconnect_required", e.Message);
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
