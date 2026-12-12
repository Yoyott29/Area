using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Area.Infrastructure.OAuth;

/// <summary>
/// Hands out an access token that is good for at least RefreshMargin, refreshing it when needed.
/// Concurrency rule: compare-and-swap on the stored access-token blob. Every write is an
/// UPDATE ... WHERE id = @id AND access_token_enc = @blob-we-read, and the blob changes on each write
/// (random nonce). The caller that loses the swap drops its own result and returns the winner's token,
/// so a row never ends up with a half-written or older pair.
/// </summary>
public sealed class ConnectionTokens(
    AreaDb db,
    TokenProtector protector,
    OAuthProviders providers,
    OAuthTokenClient client,
    TimeProvider clock,
    ILogger<ConnectionTokens> logger)
{
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    /// <summary>Picks the user's oldest connection of this service. Throws ConnectionMissingException,
    /// ReconnectRequiredException, or an OAuthException when the provider fails; a transient failure
    /// leaves the row as it was.</summary>
    public async Task<string> GetValidAccessTokenAsync(Guid userId, string serviceId, CancellationToken ct = default)
    {
        var row = await LoadAsync(userId, serviceId, ct) ?? throw new ConnectionMissingException(serviceId);
        if (row.Status != "active")
        {
            throw new ReconnectRequiredException(serviceId);
        }
        if (row.ExpiresAt is null || row.ExpiresAt > clock.GetUtcNow() + RefreshMargin)
        {
            return protector.ReadAccessToken(row);
        }
        return await RefreshAsync(row, ct);
    }

    private async Task<string> RefreshAsync(UserService row, CancellationToken ct)
    {
        var provider = providers.ForService(row.ServiceId) ?? throw new ConnectionMissingException(row.ServiceId);
        var refreshToken = protector.ReadRefreshToken(row);
        if (refreshToken is null)
        {
            return await NeedsReconnectAsync(row, ct);
        }

        OAuthTokens fresh;
        try
        {
            fresh = await client.RefreshAsync(provider, refreshToken, ct);
        }
        catch (OAuthInvalidGrantException)
        {
            return await NeedsReconnectAsync(row, ct);
        }

        // SetTokens stays the only code that encrypts: it fills a scratch row whose columns are copied over.
        var scratch = new UserService();
        protector.SetTokens(scratch, fresh.AccessToken, fresh.RefreshToken ?? refreshToken);
        var (access, refresh, version) = (scratch.AccessTokenEnc, scratch.RefreshTokenEnc, scratch.KeyVersion);
        var expiresAt = fresh.ExpiresIn is { } lifetime ? clock.GetUtcNow() + lifetime : (DateTimeOffset?)null;
        var scopes = fresh.Scopes ?? row.Scopes;
        var seen = row.AccessTokenEnc;

        var written = await db.UserServices
            .Where(s => s.Id == row.Id && s.AccessTokenEnc == seen && s.Status == "active")
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.AccessTokenEnc, access)
                .SetProperty(s => s.RefreshTokenEnc, refresh)
                .SetProperty(s => s.KeyVersion, version)
                .SetProperty(s => s.ExpiresAt, expiresAt)
                .SetProperty(s => s.Scopes, scopes), ct);
        return written == 1 ? fresh.AccessToken : await AdoptCurrentAsync(row, ct);
    }

    // The provider cannot refresh this grant: flag the row once so nobody keeps asking.
    // If the swap fails, a concurrent refresh changed the row first, and its result is the truth.
    private async Task<string> NeedsReconnectAsync(UserService row, CancellationToken ct)
    {
        var seen = row.AccessTokenEnc;
        var flagged = await db.UserServices
            .Where(s => s.Id == row.Id && s.AccessTokenEnc == seen && s.Status == "active")
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, "needs_reconnect"), ct);
        if (flagged == 1)
        {
            logger.LogWarning("Service {ServiceId} of user {UserId} needs to be reconnected.",
                row.ServiceId, row.UserId);
            throw new ReconnectRequiredException(row.ServiceId);
        }
        return await AdoptCurrentAsync(row, ct);
    }

    // Lost the swap: read what the winner stored.
    private async Task<string> AdoptCurrentAsync(UserService row, CancellationToken ct)
    {
        var current = await LoadAsync(row.UserId, row.ServiceId, ct, row.Id)
            ?? throw new ConnectionMissingException(row.ServiceId);
        return current.Status == "active"
            ? protector.ReadAccessToken(current)
            : throw new ReconnectRequiredException(row.ServiceId);
    }

    private Task<UserService?> LoadAsync(Guid userId, string serviceId, CancellationToken ct, Guid? id = null) =>
        db.UserServices.AsNoTracking()
            .Where(s => s.UserId == userId && s.ServiceId == serviceId && (id == null || s.Id == id))
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .FirstOrDefaultAsync(ct);
}
