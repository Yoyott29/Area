using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Discord;

public sealed record SendWebhookMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(2000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Description("Texte du message, de 1 à 2000 caractères")] string Content,
    [property: Description("Webhook Discord vers lequel publier, utilisé quand l'automatisation n'a pas de connexion enregistrée")] string? WebhookUrl = null);

public sealed record SendWebhookMessageOutput(
    [property: Description("Texte qui a été envoyé")] string Content);

/// <summary>Posts a message to a Discord channel through the user's webhook.</summary>
public sealed class SendWebhookMessageReaction(IHttpClientFactory httpClients)
    : Reaction<SendWebhookMessageParams, SendWebhookMessageOutput>
{
    public override string Type => "discord.send_webhook_message";

    public override string Description => "Envoie un message dans un canal Discord par un webhook.";

    protected override async Task<SendWebhookMessageOutput> ExecuteAsync(
        SendWebhookMessageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        await DiscordWebhook.PostAsync(httpClients, parameters.WebhookUrl, new { content = parameters.Content }, ctx, ct);

        // A 2xx answer carries an empty body: what was sent is the only thing worth recording.
        return new SendWebhookMessageOutput(parameters.Content);
    }
}
