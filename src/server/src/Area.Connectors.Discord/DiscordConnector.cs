using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Discord;

public static class DiscordConnector
{
    /// <summary>Name of the HttpClient the node asks the factory for; tests replace its handler.</summary>
    public const string HttpClientName = "discord";

    public static IServiceCollection AddDiscordConnector(this IServiceCollection services)
    {
        services.AddHttpClient(HttpClientName);
        services.AddService(new ServiceInfo("discord", "Discord", AuthKind.WebhookUrl));
        services.AddNode<SendWebhookMessageReaction>();
        services.AddNode<SendEmbedMessageReaction>();
        return services;
    }
}
