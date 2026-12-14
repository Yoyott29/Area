using Microsoft.Extensions.Configuration;

namespace Area.DemoIdp;

/// <summary>
/// The demo identity provider's settings. They are read from the process environment (the host
/// configuration includes it), so a container is configured with plain environment variables.
/// The values are demo constants, not secrets: the defaults work as they are on one machine.
/// </summary>
internal sealed class DemoIdpOptions
{
    public const string ClientIdKey = "DEMO_IDP_CLIENT_ID";
    public const string ClientSecretKey = "DEMO_IDP_CLIENT_SECRET";
    public const string RedirectUrisKey = "DEMO_IDP_REDIRECT_URIS";
    public const string AccountEmailKey = "DEMO_IDP_ACCOUNT_EMAIL";
    public const string AccountNameKey = "DEMO_IDP_ACCOUNT_NAME";

    /// <summary>The name the consent page gives to the only application this provider knows.</summary>
    public const string ApplicationName = "AREA";

    /// <summary>The stable subject of the one demo account.</summary>
    public const string AccountSubject = "demo-user";

    public required string ClientId { get; init; }

    public required string ClientSecret { get; init; }

    /// <summary>The exact redirect URIs the client may use, compared character for character.</summary>
    public required IReadOnlyList<string> RedirectUris { get; init; }

    public required string AccountEmail { get; init; }

    public required string AccountName { get; init; }

    public static DemoIdpOptions From(IConfiguration configuration) => new()
    {
        ClientId = Pick(configuration, ClientIdKey, "area-demo"),
        ClientSecret = Pick(configuration, ClientSecretKey, "area-demo-secret"),
        RedirectUris = Pick(configuration, RedirectUrisKey, "http://localhost:8080/connections/callback")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        AccountEmail = Pick(configuration, AccountEmailKey, "demo.user@example.test"),
        AccountName = Pick(configuration, AccountNameKey, "Demo User"),
    };

    private static string Pick(IConfiguration configuration, string key, string fallback) =>
        string.IsNullOrWhiteSpace(configuration[key]) ? fallback : configuration[key]!.Trim();
}
