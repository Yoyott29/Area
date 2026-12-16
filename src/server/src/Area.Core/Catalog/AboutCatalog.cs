using Area.Abstractions;
using Area.Core.Registry;

namespace Area.Core.Catalog;

/// <summary>
/// The services part of about.json, generated once from the registry.
/// There is no second, hand-written catalogue (ENG-EXT).
/// </summary>
public sealed class AboutCatalog
{
    /// <summary>Bump only on a breaking change of the about.json shape.</summary>
    public const int AboutVersion = 1;

    public AboutCatalog(INodeRegistry registry)
    {
        Services = registry.Services
            .Select(s => new ServiceDoc(
                s.Id,
                s.DisplayName,
                AuthName(s.Auth),
                s.Category,
                s.Color,
                s.Icon,
                s.Description,
                s.AuthHelp,
                s.AuthHelpUrl,
                Fields(s),
                s.ConnectionServiceId ?? s.Id,
                registry.NodesOf(s.Id, NodeKind.Trigger).Select(Describe).ToList(),
                registry.NodesOf(s.Id, NodeKind.Reaction).Select(Describe).ToList())
            {
                Connectable = s.Auth is AuthKind.ApiKey or AuthKind.WebhookUrl,
            })
            .ToList();
    }

    public IReadOnlyList<ServiceDoc> Services { get; }

    public static readonly ConditionsDoc Conditions = new(
        ["equals", "not_equals", "contains", "not_contains", "starts_with", "ends_with",
            "greater_than", "less_than", "is_empty", "is_not_empty", "is_true", "is_false"],
        ["rules", "code"]);

    /// <summary>
    /// oauthConfigured says whether an OAuth provider serves a connection service id; null means none
    /// (no database configuration), so OAuth2 services are not connectable.
    /// </summary>
    public AboutDocument About(string? clientHost, DateTimeOffset now, Func<string, bool>? oauthConfigured = null)
    {
        var services = Services
            .Select(s => s.Auth == "oauth2" ? s with { Connectable = oauthConfigured?.Invoke(s.ConnectionService) ?? false } : s)
            .ToList();
        return new(new ClientInfo(clientHost), new ServerInfo(now.ToUnixTimeSeconds(), AboutVersion, services, Conditions));
    }

    private static IReadOnlyList<CredentialFieldDoc> Fields(ServiceInfo s)
    {
        if (s.CredentialFields.Count > 0)
        {
            return s.CredentialFields.Select(f => new CredentialFieldDoc(f.Key, f.Label, f.Secret, f.Placeholder)).ToList();
        }
        return s.Auth switch
        {
            AuthKind.ApiKey => [new CredentialFieldDoc("token", "Token / API key", true, null)],
            AuthKind.WebhookUrl => [new CredentialFieldDoc("webhook_url", "Webhook URL", true, null)],
            _ => [],
        };
    }

    private static NodeDoc Describe(INodeType node) => new(
        Name: node.Type[(node.Type.IndexOf('.') + 1)..],
        Type: node.Type,
        Description: node.Description,
        DefaultPollIntervalSeconds: node is ITriggerNode t ? (int)t.DefaultPollInterval.TotalSeconds : null,
        Params: Schemas.Parameters(node.ParametersType),
        Outputs: Schemas.Outputs(node.OutputType));

    private static string AuthName(AuthKind auth) => auth switch
    {
        AuthKind.None => "none",
        AuthKind.OAuth2 => "oauth2",
        AuthKind.WebhookUrl => "webhook_url",
        AuthKind.ApiKey => "api_key",
        _ => throw new ArgumentOutOfRangeException(nameof(auth), auth, null),
    };
}
