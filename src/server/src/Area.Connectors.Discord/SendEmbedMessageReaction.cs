using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Discord;

// Discord's own embed limits: 256 characters of title, 4096 of description, a colour that fits in 24 bits.
public sealed record SendEmbedMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(256, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Description("Titre de la carte, de 1 à 256 caractères")] string Title,
    [property: StringLength(4096, ErrorMessage = ValidationMessages.MaxLength), Description("Texte de la carte, 4096 caractères au plus")] string? Description = null,
    [property: RegularExpression(SendEmbedMessageParams.UrlPattern, ErrorMessage = SendEmbedMessageParams.UrlMessage),
        Description("Adresse web ouverte par un clic sur le titre (facultatif)")] string? Url = null,
    [property: Range(0, 0xFFFFFF, ErrorMessage = ValidationMessages.Range),
        Description("Couleur de la bordure, en nombre décimal (par exemple 15158332 pour le rouge)")] int? Color = null,
    [property: Description("Webhook Discord vers lequel publier, utilisé quand l'automatisation n'a pas de connexion enregistrée")] string? WebhookUrl = null)
{
    public const string UrlPattern = @"^https?://\S+$";

    public const string UrlMessage = "Le champ {0} doit être une adresse web commençant par http:// ou https://, sans espace.";
}

public sealed record SendEmbedMessageOutput(
    [property: Description("Titre de la carte qui a été envoyée")] string Title);

/// <summary>Posts a rich card (an embed: title, text, link, colour) to a Discord channel through the user's webhook.</summary>
public sealed class SendEmbedMessageReaction(IHttpClientFactory httpClients)
    : Reaction<SendEmbedMessageParams, SendEmbedMessageOutput>
{
    public override string Type => "discord.send_embed_message";

    public override string Description => "Envoie une carte enrichie (titre, texte, lien, couleur) dans un canal Discord par un webhook.";

    protected override async Task<SendEmbedMessageOutput> ExecuteAsync(
        SendEmbedMessageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        // Discord refuses a null field inside an embed, so only the fields that were given are sent.
        var embed = new Dictionary<string, object> { ["title"] = parameters.Title };
        if (!string.IsNullOrEmpty(parameters.Description))
        {
            embed["description"] = parameters.Description;
        }
        if (!string.IsNullOrEmpty(parameters.Url))
        {
            embed["url"] = parameters.Url;
        }
        if (parameters.Color is { } color)
        {
            embed["color"] = color;
        }

        await DiscordWebhook.PostAsync(httpClients, parameters.WebhookUrl, new { embeds = new[] { embed } }, ctx, ct);
        return new SendEmbedMessageOutput(parameters.Title);
    }
}
