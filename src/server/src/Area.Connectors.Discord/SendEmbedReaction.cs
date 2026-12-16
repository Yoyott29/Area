using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Net.Http.Json;
using Area.Abstractions;

namespace Area.Connectors.Discord;

public sealed record SendEmbedParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(256, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de l'embed (256 caractères maximum)")] string Title,
    [property: StringLength(4000, ErrorMessage = ValidationMessages.MaxLength), DataType(DataType.MultilineText),
        Description("Texte de l'embed (4000 caractères maximum)")] string? Description = null,
    [property: Description("Couleur de la bande latérale en hexadécimal, par exemple #5865F2")] string? Color = null,
    [property: Description("Adresse ouverte en cliquant sur le titre")] string? Url = null,
    [property: Description("Adresse de l'image affichée dans l'embed")] string? ImageUrl = null,
    [property: StringLength(2048, ErrorMessage = ValidationMessages.MaxLength), Description("Texte de pied de l'embed")] string? Footer = null,
    [property: Description("Webhook Discord vers lequel publier, utilisé quand l'automatisation n'a pas de connexion enregistrée")] string? WebhookUrl = null);

public sealed record SendEmbedOutput([property: Description("Titre qui a été envoyé")] string Title);

/// <summary>Posts a rich embed to a Discord channel through the user's webhook.</summary>
public sealed class SendEmbedReaction(IHttpClientFactory httpClients) : Reaction<SendEmbedParams, SendEmbedOutput>
{
    public override string Type => "discord.send_embed";

    public override string Description => "Envoie un message enrichi (embed) dans un canal Discord par un webhook.";

    protected override async Task<SendEmbedOutput> ExecuteAsync(SendEmbedParams p, ReactionContext ctx, CancellationToken ct)
    {
        string? webhook;
        try
        {
            webhook = await Credentials.ReadAsync(ctx.Connection, "webhook_url", ct);
        }
        catch (PermanentNodeException)
        {
            webhook = p.WebhookUrl;
        }
        if (!Uri.TryCreate(webhook, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new PermanentNodeException("invalid_webhook", "The Discord webhook URL is not a valid https address.");
        }

        var embed = new Dictionary<string, object> { ["title"] = p.Title };
        if (!string.IsNullOrWhiteSpace(p.Description)) embed["description"] = p.Description;
        if (!string.IsNullOrWhiteSpace(p.Url)) embed["url"] = p.Url;
        if (!string.IsNullOrWhiteSpace(p.ImageUrl)) embed["image"] = new { url = p.ImageUrl };
        if (!string.IsNullOrWhiteSpace(p.Footer)) embed["footer"] = new { text = p.Footer };
        if (!string.IsNullOrWhiteSpace(p.Color))
        {
            var hex = p.Color.Trim().TrimStart('#');
            if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            {
                throw new PermanentNodeException("invalid_color", "The color must be a hex value such as #5865F2.");
            }
            embed["color"] = rgb;
        }

        try
        {
            using var response = await httpClients.CreateClient(DiscordConnector.HttpClientName)
                .PostAsJsonAsync(uri, new { embeds = new[] { embed } }, ct);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                throw status is 429 or >= 500
                    ? new TransientNodeException($"Discord answered HTTP {status}.", response.Headers.RetryAfter?.Delta)
                    : new PermanentNodeException("webhook_rejected", $"Discord refused the embed (HTTP {status}): bad webhook or payload.");
            }
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"Discord is unreachable: {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("Discord did not answer in time.");
        }
        return new SendEmbedOutput(p.Title);
    }
}
