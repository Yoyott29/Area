using Area.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Area.Infrastructure.OAuth;

/// <summary>
/// One OAuth2 service as the Services page shows it. Status and Credential are stable codes the clients
/// translate; Credential names the token the service's nodes run on for this user. Never carries a token.
/// </summary>
public sealed record ConnectionStatus(
    string ServiceId, bool Connectable, string Status, string? ExternalAccount, string Credential);

public static class ConnectionStatusCodes
{
    public const string Connected = "connected";
    public const string NeedsReconnect = "needs_reconnect";
    public const string NotConnected = "not_connected";
}

public static class ConnectionCredentialCodes
{
    public const string UserGrant = "user_grant";
    public const string DeploymentToken = "deployment_token";
    public const string None = "none";
}

/// <summary>
/// Reads the user's connections with the rule the nodes follow: the user's grant when it is active, the
/// deployment's credential when the user has none, nothing when the grant must be reconnected.
/// </summary>
public sealed class ConnectionStatuses(
    AreaDb db, OAuthProviders providers, IEnumerable<DeploymentCredential> deploymentCredentials)
{
    public async Task<IReadOnlyList<ConnectionStatus>> ListAsync(
        Guid userId, IEnumerable<string> serviceIds, CancellationToken ct)
    {
        // Same order as ConnectionTokens: the oldest connection is the one the nodes get.
        var rows = await db.UserServices.AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new { s.ServiceId, s.ExternalAccount, s.Status })
            .ToListAsync(ct);
        var fallbacks = deploymentCredentials.Select(c => c.ServiceId).ToHashSet(StringComparer.Ordinal);

        return serviceIds.Select(serviceId =>
        {
            var row = rows.FirstOrDefault(r => r.ServiceId == serviceId);
            var (status, credential) = row switch
            {
                { Status: "active" } => (ConnectionStatusCodes.Connected, ConnectionCredentialCodes.UserGrant),
                not null => (ConnectionStatusCodes.NeedsReconnect, ConnectionCredentialCodes.None),
                null => (ConnectionStatusCodes.NotConnected, fallbacks.Contains(serviceId)
                    ? ConnectionCredentialCodes.DeploymentToken
                    : ConnectionCredentialCodes.None),
            };
            return new ConnectionStatus(
                serviceId, providers.ForService(serviceId) is not null, status, row?.ExternalAccount, credential);
        }).ToList();
    }
}
