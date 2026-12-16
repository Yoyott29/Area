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
        services.AddService(new ServiceInfo("discord", "Discord", AuthKind.WebhookUrl)
        {
            Category = ServiceCategories.Communication,
            Color = "#5865F2",
            Icon = "discord",
            Description = "Messagerie communautaire : publiez des messages dans vos salons.",
            AuthHelp = "Dans Discord, ouvrez les paramètres du salon > Intégrations > Webhooks, créez un webhook et copiez son URL.",
            AuthHelpUrl = "https://support.discord.com/hc/fr/articles/228383668",
            CredentialFields = [new("webhook_url", "URL du webhook", true, "https://discord.com/api/webhooks/...")],
        });
        services.AddNode<SendWebhookMessageReaction>();
        services.AddNode<SendEmbedReaction>();
        return services;
    }
}
