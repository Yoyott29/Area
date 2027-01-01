using Area.Abstractions;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Area.Infrastructure.OAuth;

/// <summary>Declares that a service is connected with an API key the user pastes, see AddApiKeyService.</summary>
public sealed record ApiKeyService(string ServiceId);

/// <summary>
/// Stores the API key of a service as a user_services row, next to the OAuth2 grants: same encryption, same
/// reader (ConnectionTokens, which never refreshes a row without an expiry) and same removal.
/// </summary>
public sealed class ApiKeyConnections(AreaDb db, TokenProtector protector, IEnumerable<ApiKeyService> services)
{
    /// <summary>The ExternalAccount of a key row: a key names no account. It marks the row as a key, and makes
    /// the unique index on (user, service, account) hold one key per service. Never shown to a client.</summary>
    public const string Account = "area:api_key";

    private const int Attempts = 3;

    /// <summary>An OAuth2 service never takes a key: its rows are grants, refreshed and revoked as such.</summary>
    public bool Accepts(ServiceInfo service) =>
        service.Auth != AuthKind.OAuth2 && services.Any(s => s.ServiceId == service.Id);

    /// <summary>Stores the key, in place of the previous one if there is one. False when the account is gone.</summary>
    public async Task<bool> StoreAsync(Guid userId, string serviceId, string apiKey, CancellationToken ct)
    {
        var row = new UserService { UserId = userId, ServiceId = serviceId, ExternalAccount = Account };
        protector.SetTokens(row, apiKey, null);
        var (secret, version) = (row.AccessTokenEnc, row.KeyVersion);

        for (var attempt = 1; ; attempt++)
        {
            var replaced = await db.UserServices
                .Where(s => s.UserId == userId && s.ServiceId == serviceId && s.ExternalAccount == Account)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.AccessTokenEnc, secret)
                    .SetProperty(s => s.KeyVersion, version)
                    .SetProperty(s => s.Status, "active"), ct);
            if (replaced > 0)
            {
                return true;
            }

            db.UserServices.Add(row);
            try
            {
                await db.SaveChangesAsync(ct);
                return true;
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation,
            })
            {
                return false;
            }
            catch (DbUpdateException e) when (attempt < Attempts && e.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
            {
                // A parallel request inserted the row first: go around and replace its key.
                db.ChangeTracker.Clear();
            }
        }
    }
}
