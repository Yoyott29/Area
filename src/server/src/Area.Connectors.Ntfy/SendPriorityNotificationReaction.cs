using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Ntfy;

public sealed record SendPriorityNotificationParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Sujet ntfy sur lequel publier : tous les appareils abonnés reçoivent la notification")] string Topic,
    [property: Description("Titre de la notification ; accepte les {{ references }}")] string? Title,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte de la notification ; accepte les {{ references }}")] string Message,
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(1, 5, ErrorMessage = ValidationMessages.Range),
        Description("Priorité de 1 (minimale) à 5 (urgente) ; à partir de 4 le téléphone sonne et vibre plus longtemps")] int Priority,
    [property: RegularExpression(SendPriorityNotificationParams.ClickPattern, ErrorMessage = SendPriorityNotificationParams.ClickMessage),
        Description("Adresse web ouverte quand on touche la notification (facultatif)")] string? Click = null)
{
    // Printable ASCII only: the address travels in an HTTP header, where a line break or a non-ASCII character does not fit.
    public const string ClickPattern = @"^https?://[\x21-\x7E]+$";

    public const string ClickMessage =
        "Le champ {0} doit être une adresse web commençant par http:// ou https://, sans espace ni caractère accentué.";
}

public sealed record SendPriorityNotificationOutput(
    [property: Description("Identifiant donné par ntfy à la notification ; vide si ntfy n'en a pas renvoyé")] string MessageId,
    [property: Description("Priorité avec laquelle la notification a été envoyée, de 1 à 5")] int Priority);

/// <summary>A notification with an explicit priority and, if given, the address a tap opens.</summary>
public sealed class SendPriorityNotificationReaction([FromKeyedServices(NtfyConnector.HttpClientKey)] HttpClient http)
    : Reaction<SendPriorityNotificationParams, SendPriorityNotificationOutput>
{
    public override string Type => "ntfy.send_priority_notification";

    public override string Description => "Envoie une notification push avec une priorité choisie et un lien ouvert au toucher.";

    protected override async Task<SendPriorityNotificationOutput> ExecuteAsync(
        SendPriorityNotificationParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var messageId = await NtfyPublisher.PublishAsync(http, parameters.Topic, parameters.Title, parameters.Message, ctx, headers =>
        {
            headers.TryAddWithoutValidation("Priority", parameters.Priority.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(parameters.Click))
            {
                headers.TryAddWithoutValidation("Click", parameters.Click);
            }
        }, ct);
        return new SendPriorityNotificationOutput(messageId, parameters.Priority);
    }
}
