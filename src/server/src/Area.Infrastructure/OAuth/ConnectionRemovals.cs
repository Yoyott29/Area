using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Area.Infrastructure.OAuth;

/// <summary>
/// Gives a service its grant back: the user_services row goes away, and the provider is told first when
/// it publishes a revocation endpoint. The row goes either way, because a provider that is down must not
/// leave a connection a user cannot remove. A run in flight keeps the token it already read; a refresh
/// racing the delete lands on a row that is gone and writes nothing.
/// </summary>
public sealed class ConnectionRemovals(
    AreaDb db, TokenProtector protector, OAuthProviders providers, OAuthTokenClient client,
    ILogger<ConnectionRemovals> logger)
{
    /// <summary>True when a row left the database, which is what the caller answers. Every row of this
    /// user and service goes, oldest first: the order ConnectionTokens reads in.</summary>
    public async Task<bool> DisconnectAsync(Guid userId, string serviceId, CancellationToken ct)
    {
        foreach (var row in await db.UserServices.AsNoTracking()
                 .Where(s => s.UserId == userId && s.ServiceId == serviceId)
                 .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
                 .ToListAsync(ct))
        {
            await RevokeAsync(row, ct);
        }

        // Deleted by its own filter, not from the rows just read: a row added between the two belongs to
        // the user too, and nobody should have to reconnect a second time to get rid of it.
        return await db.UserServices
            .Where(s => s.UserId == userId && s.ServiceId == serviceId)
            .ExecuteDeleteAsync(ct) > 0;
    }

    /// <summary>Tells every provider this user has a grant with, ahead of deleting their account. Best
    /// effort, like a disconnect: an unreachable provider never keeps the account in the database.</summary>
    public async Task RevokeGrantsAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.UserServices.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(ct);
        foreach (var row in rows)
        {
            await RevokeAsync(row, ct);
        }
    }

    // One grant, one call, one line in the log: a grant that cannot be named is dropped without one.
    private async Task<bool> RevokeAsync(UserService row, CancellationToken ct)
    {
        if (providers.ForService(row.ServiceId) is not { } provider || provider.RevocationEndpoint is null)
        {
            return false;
        }
        string accessToken;
        try
        {
            accessToken = protector.ReadAccessToken(row);
        }
        catch (InvalidOperationException)
        {
            // Encrypted with a key that is gone: the token cannot be read, so the provider is not asked.
            logger.LogWarning("The stored {ServiceId} token of user {UserId} cannot be read; it is not revoked.",
                row.ServiceId, row.UserId);
            return false;
        }

        var revoked = await client.RevokeAccessTokenAsync(provider, accessToken, ct);
        logger.LogInformation("{ServiceId} of user {UserId} disconnected ({Outcome}).",
            row.ServiceId, row.UserId, revoked ? "revoked at the provider" : "not revoked");
        return revoked;
    }
}
