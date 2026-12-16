using System.Text.Json;

namespace Area.Abstractions;

/// <summary>Reads the secret stored for an ApiKey / WebhookUrl connection (see <see cref="ServiceInfo.CredentialFields"/>).</summary>
public static class Credentials
{
    /// <summary>
    /// The value of one credential field. A stored secret that is a JSON object is read by key; any other
    /// secret is the raw value of the single field, returned whatever the key asked.
    /// Throws a permanent not_connected error when the field is missing or empty.
    /// </summary>
    public static string Read(string stored, string key)
    {
        var trimmed = stored.Trim();
        if (trimmed.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(value.GetString()))
                {
                    return value.GetString()!.Trim();
                }
            }
            catch (JsonException)
            {
                return trimmed;
            }
            throw new PermanentNodeException("not_connected", $"The connection has no '{key}' value: connect the service again.");
        }
        return trimmed;
    }

    /// <summary>Reads the user's connection and one of its fields in one call.</summary>
    public static async Task<string> ReadAsync(IConnectionAccessor connection, string key, CancellationToken ct) =>
        Read(await connection.GetAccessTokenAsync(ct), key);
}
