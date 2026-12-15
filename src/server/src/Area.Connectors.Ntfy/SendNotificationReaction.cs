using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Ntfy;

public sealed record SendNotificationParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Sujet ntfy sur lequel publier : tous les appareils abonnés reçoivent la notification")] string Topic,
    [property: Description("Titre de la notification ; accepte les {{ references }}")] string? Title,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte de la notification ; accepte les {{ references }}")] string Message);

public sealed record SendNotificationOutput(
    [property: Description("Identifiant donné par ntfy à la notification ; vide si ntfy n'en a pas renvoyé")] string MessageId);

public sealed class SendNotificationReaction([FromKeyedServices(NtfyConnector.HttpClientKey)] HttpClient http)
    : Reaction<SendNotificationParams, SendNotificationOutput>
{
    /// <summary>
    /// Measured on ntfy.sh: 4095 bytes stay a text notification, 4096 and more become an
    /// "attachment.txt" and the phone shows "You received a file" instead of the text.
    /// </summary>
    public const int MaxMessageBytes = 4095;

    public override string Type => "ntfy.send_notification";

    public override string Description => "Envoie une notification push à tous les appareils abonnés à un sujet ntfy.";

    protected override async Task<SendNotificationOutput> ExecuteAsync(
        SendNotificationParams parameters, ReactionContext ctx, CancellationToken ct) =>
        new(await NtfyPublisher.PublishAsync(http, parameters.Topic, parameters.Title, parameters.Message, ctx, null, ct));
}
