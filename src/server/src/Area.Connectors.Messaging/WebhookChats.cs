using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record SlackParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message")] string Text,
    [property: DefaultValue(true), Description("Interpréter le formatage Slack (mrkdwn)")] bool Mrkdwn = true,
    [property: Description("Webhook Slack, utilisé si aucune connexion n'est enregistrée")] string? WebhookUrl = null) : IWebhookParams;

public sealed class SlackSendMessage(IHttpClientFactory f) : WebhookReaction<SlackParams>(f)
{
    public override string Type => "slack.send_message";
    public override string Description => "Publie un message dans un canal Slack par un webhook entrant.";
    protected override string Service => "Slack";
    protected override object Body(SlackParams p) => new { text = p.Text, mrkdwn = p.Mrkdwn };
}

public sealed record TeamsParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message")] string Text,
    [property: Description("Webhook Teams, utilisé si aucune connexion n'est enregistrée")] string? WebhookUrl = null) : IWebhookParams;

public sealed class TeamsSendMessage(IHttpClientFactory f) : WebhookReaction<TeamsParams>(f)
{
    public override string Type => "teams.send_message";
    public override string Description => "Publie un message dans un canal Microsoft Teams (workflow ou webhook entrant).";
    protected override string Service => "Teams";
    protected override object Body(TeamsParams p) => new
    {
        type = "message",
        attachments = new[]
        {
            new
            {
                contentType = "application/vnd.microsoft.card.adaptive",
                content = new
                {
                    type = "AdaptiveCard",
                    version = "1.4",
                    body = new[] { new { type = "TextBlock", text = p.Text, wrap = true } },
                },
            },
        },
    };
}

public sealed record MattermostParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message (Markdown accepté)")] string Text,
    [property: Description("Nom d'affichage de l'expéditeur (facultatif)")] string? Username = null,
    [property: Description("Webhook Mattermost, utilisé si aucune connexion n'est enregistrée")] string? WebhookUrl = null) : IWebhookParams;

public sealed class MattermostSendMessage(IHttpClientFactory f) : WebhookReaction<MattermostParams>(f)
{
    public override string Type => "mattermost.send_message";
    public override string Description => "Publie un message dans un canal Mattermost par un webhook entrant.";
    protected override string Service => "Mattermost";
    protected override object Body(MattermostParams p) =>
        string.IsNullOrWhiteSpace(p.Username) ? new { text = p.Text } : new { text = p.Text, username = p.Username };
}

public sealed record TextParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message")] string Text,
    [property: Description("Webhook, utilisé si aucune connexion n'est enregistrée")] string? WebhookUrl = null) : IWebhookParams;

public sealed class RocketChatSendMessage(IHttpClientFactory f) : WebhookReaction<TextParams>(f)
{
    public override string Type => "rocketchat.send_message";
    public override string Description => "Publie un message dans un canal Rocket.Chat par un webhook entrant.";
    protected override string Service => "Rocket.Chat";
    protected override object Body(TextParams p) => new { text = p.Text };
}

public sealed class GoogleChatSendMessage(IHttpClientFactory f) : WebhookReaction<TextParams>(f)
{
    public override string Type => "google_chat.send_message";
    public override string Description => "Publie un message dans un espace Google Chat par un webhook entrant.";
    protected override string Service => "Google Chat";
    protected override object Body(TextParams p) => new { text = p.Text };
}
