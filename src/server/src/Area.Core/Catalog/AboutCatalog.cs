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
                registry.NodesOf(s.Id, NodeKind.Trigger).Select(Describe).ToList(),
                registry.NodesOf(s.Id, NodeKind.Reaction).Select(Describe).ToList()))
            .ToList();
    }

    public IReadOnlyList<ServiceDoc> Services { get; }

    public AboutDocument About(string? clientHost, DateTimeOffset now) =>
        new(new ClientInfo(clientHost), new ServerInfo(now.ToUnixTimeSeconds(), AboutVersion, Services));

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
        _ => throw new ArgumentOutOfRangeException(nameof(auth), auth, null),
    };
}
