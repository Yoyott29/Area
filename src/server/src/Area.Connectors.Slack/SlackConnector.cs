using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Slack;

public static class SlackConnector
{
    public const string HttpClientName = "slack";

    public static IServiceCollection AddSlackConnector(this IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName);

        // The connection comes from the OAuth layer. The operator configures the Slack app with the bot scopes
        // channels:read, channels:history and chat:write; a private channel also needs groups:read and
        // groups:history. A bot token has no expiry and no refresh token: it is used until Slack refuses it
        // (token_revoked, invalid_auth...), and the user then connects Slack again from the Services page.
        // There is no deployment-wide token to fall back on.
        services.AddService(new ServiceInfo("slack", "Slack", AuthKind.OAuth2));
        services.AddNode<NewMessageTrigger>();
        services.AddNode<PostMessageReaction>();
        return services;
    }
}

/// <summary>What a Slack channel id and a message timestamp look like, as the parameters of both nodes accept them.</summary>
internal static class SlackIds
{
    // C public channel, G private channel or group, D direct message, P multi-party direct message.
    public const string ChannelPattern = @"^[CGDP][A-Z0-9]{8,12}$";

    // Ten digits of epoch seconds, a dot, six digits of microseconds.
    public const string TimestampPattern = @"^\d{10}\.\d{6}$";

    public const string ChannelMessage =
        "Le champ {0} doit être un identifiant de canal Slack, par exemple C0123456789 : le nom du canal n'est pas accepté.";

    public const string TimestampMessage =
        "Le champ {0} doit être l'horodatage d'un message Slack, par exemple 1700000000.000100.";
}
