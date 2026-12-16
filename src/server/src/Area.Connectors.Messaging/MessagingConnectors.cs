using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Area.Connectors.Messaging;

public static class MessagingConnectors
{
    /// <summary>Name of the HttpClient the nodes of this project ask the factory for.</summary>
    public const string HttpClientName = "messaging";

    public static IServiceCollection AddMessagingConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IWebhookInbox, InMemoryWebhookInbox>();

        Hook(services, "slack", "Slack", null, "#4A154B", "Messagerie d'équipe : publiez des messages dans vos canaux.",
            "Dans Slack, créez une application avec « Incoming Webhooks », activez-la puis ajoutez un webhook à un canal et copiez son URL.",
            "https://api.slack.com/messaging/webhooks");
        services.AddNode<SlackSendMessage>();
        Hook(services, "teams", "Microsoft Teams", null, "#6264A7", "Messagerie Microsoft : publiez des messages dans un canal Teams.",
            "Dans le canal Teams, ouvrez « Workflows » et créez le modèle « Publier dans un canal quand une requête webhook est reçue », puis copiez l'URL.",
            "https://support.microsoft.com/fr-fr/office/créer-des-webhooks-entrants-avec-workflows-pour-microsoft-teams-8ae491c7-0394-4861-ba59-055e33f75498");
        services.AddNode<TeamsSendMessage>();
        Hook(services, "mattermost", "Mattermost", "mattermost", "#0058CC", "Messagerie d'équipe open source : publiez dans vos canaux.",
            "Dans Mattermost, ouvrez Intégrations > Webhooks entrants, créez un webhook pour un canal et copiez son URL.",
            "https://developers.mattermost.com/integrate/webhooks/incoming/");
        services.AddNode<MattermostSendMessage>();
        Hook(services, "rocketchat", "Rocket.Chat", "rocketdotchat", "#F5455C", "Messagerie d'équipe open source : publiez dans vos canaux.",
            "Dans Rocket.Chat, ouvrez Administration > Intégrations, créez un webhook entrant et copiez son URL.",
            "https://docs.rocket.chat/docs/integrations");
        services.AddNode<RocketChatSendMessage>();
        Hook(services, "google_chat", "Google Chat", "googlechat", "#00AC47", "Messagerie Google : publiez dans un espace Google Chat.",
            "Dans l'espace Google Chat, ouvrez Applications et intégrations > Webhooks, créez un webhook et copiez son URL.",
            "https://developers.google.com/workspace/chat/quickstart/webhooks");
        services.AddNode<GoogleChatSendMessage>();

        services.AddService(new ServiceInfo("telegram", "Telegram", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Communication, Color = "#26A5E4", Icon = "telegram",
            Description = "Messagerie instantanée : recevez et envoyez des messages avec un bot.",
            AuthHelp = "Dans Telegram, discutez avec @BotFather, envoyez /newbot et copiez le jeton qu'il vous donne.",
            AuthHelpUrl = "https://t.me/BotFather",
            CredentialFields = [new("bot_token", "Jeton du bot", true, "123456:ABC-DEF...")],
        });
        services.AddNode<TelegramSendMessage>();
        services.AddNode<TelegramSendPhoto>();
        services.AddNode<TelegramNewMessage>();

        services.AddService(new ServiceInfo("webhook", "Webhook", AuthKind.None)
        {
            Category = ServiceCategories.Utility, Color = "#6B7280",
            Description = "Recevez une requête HTTP sur {API}/hooks/{identifiant du workflow}, ou appelez n'importe quelle adresse.",
        });
        services.AddNode<CatchHook>();
        services.AddNode<SendRequest>();

        Keyed(services, new ServiceInfo("pushbullet", "Pushbullet", AuthKind.ApiKey)
        {
            Color = "#4AB367", Icon = "pushbullet",
            Description = "Notifications push vers vos appareils.",
            AuthHelp = "Dans Pushbullet, ouvrez Paramètres > Compte, cliquez sur « Create Access Token » et copiez le jeton.",
            AuthHelpUrl = "https://www.pushbullet.com/#settings/account",
            CredentialFields = [new("access_token", "Jeton d'accès", true, "o.xxxxxxxx")],
        });
        services.AddNode<PushbulletPushNote>();
        Keyed(services, new ServiceInfo("gotify", "Gotify", AuthKind.ApiKey)
        {
            Color = "#3F6C9B",
            Description = "Serveur de notifications push que vous hébergez.",
            AuthHelp = "Dans l'interface de votre serveur Gotify, ouvrez Apps, créez une application et copiez son jeton.",
            AuthHelpUrl = "https://gotify.net/docs/pushmsg",
            CredentialFields =
            [
                new("server_url", "Adresse du serveur", false, "https://gotify.example.com"),
                new("app_token", "Jeton de l'application", true, "A1b2C3..."),
            ],
        });
        services.AddNode<GotifyPushMessage>();
        Keyed(services, new ServiceInfo("matrix", "Matrix", AuthKind.ApiKey)
        {
            Color = "#000000", Icon = "matrix",
            Description = "Messagerie décentralisée : envoyez des messages dans un salon.",
            AuthHelp = "Dans Element, ouvrez Paramètres > Aide et à propos, puis « Jeton d'accès » en bas, et copiez-le avec l'adresse de votre serveur.",
            AuthHelpUrl = "https://app.element.io/#/settings",
            CredentialFields =
            [
                new("homeserver_url", "Adresse du serveur Matrix", false, "https://matrix.org"),
                new("access_token", "Jeton d'accès", true, "syt_..."),
            ],
        });
        services.AddNode<MatrixSendMessage>();
        Keyed(services, new ServiceInfo("zulip", "Zulip", AuthKind.ApiKey)
        {
            Color = "#52C2AF", Icon = "zulip",
            Description = "Messagerie d'équipe organisée par canaux et sujets.",
            AuthHelp = "Dans Zulip, ouvrez Paramètres > Bots, ajoutez un bot générique puis copiez son e-mail, sa clé API et l'adresse de votre organisation.",
            AuthHelpUrl = "https://zulip.com/api/running-bots",
            CredentialFields =
            [
                new("site_url", "Adresse de l'organisation", false, "https://exemple.zulipchat.com"),
                new("bot_email", "E-mail du bot", false, "bot@exemple.zulipchat.com"),
                new("api_key", "Clé API du bot", true),
            ],
        });
        services.AddNode<ZulipSendStreamMessage>();
        Keyed(services, new ServiceInfo("pagerduty", "PagerDuty", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Developer, Color = "#06AC38", Icon = "pagerduty",
            Description = "Gestion des astreintes et des incidents.",
            AuthHelp = "Dans PagerDuty, ouvrez la page d'un service > Integrations, ajoutez « Events API v2 » et copiez l'Integration Key.",
            AuthHelpUrl = "https://support.pagerduty.com/docs/services-and-integrations",
            CredentialFields = [new("routing_key", "Clé d'intégration", true, "32 caractères")],
        });
        services.AddNode<PagerDutyTriggerIncident>();
        Keyed(services, new ServiceInfo("webex", "Webex", AuthKind.ApiKey)
        {
            Color = "#000000", Icon = "webex",
            Description = "Messagerie et visioconférence Cisco : envoyez des messages avec un bot.",
            AuthHelp = "Sur developer.webex.com, ouvrez My Webex Apps, créez un bot et copiez son jeton d'accès.",
            AuthHelpUrl = "https://developer.webex.com/my-apps/new/bot",
            CredentialFields = [new("bot_token", "Jeton du bot", true)],
        });
        services.AddNode<WebexSendMessage>();

        services.AddService(new ServiceInfo("email", "E-mail (SMTP)", AuthKind.None)
        {
            Category = ServiceCategories.Communication, Color = "#EA4335",
            Description = "Envoyez un e-mail par le serveur SMTP de la plateforme.",
        });
        services.AddNode<SendEmailSmtp>();
        return services;
    }

    private static void Hook(IServiceCollection s, string id, string name, string? icon, string color, string description, string help, string url) =>
        s.AddService(new ServiceInfo(id, name, AuthKind.WebhookUrl)
        {
            Category = ServiceCategories.Communication, Color = color, Icon = icon, Description = description,
            AuthHelp = help, AuthHelpUrl = url,
            CredentialFields = [new("webhook_url", "URL du webhook", true, "https://...")],
        });

    private static void Keyed(IServiceCollection s, ServiceInfo info) =>
        s.AddService(info with { Category = info.Category == ServiceCategories.Utility ? ServiceCategories.Communication : info.Category });
}
