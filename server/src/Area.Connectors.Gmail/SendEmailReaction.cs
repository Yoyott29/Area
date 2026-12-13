using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text;
using Area.Abstractions;

namespace Area.Connectors.Gmail;

public sealed record SendEmailParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(SendEmailParams.EmailPattern, ErrorMessage = ValidationMessages.Email),
        Description("Adresse e-mail du destinataire")] string To,
    // No default value on purpose: a missing key binds to null all the same, and the catalogue
    // keeps the order a mail client shows (to, cc, subject, body).
    [property: RegularExpression(SendEmailParams.EmailPattern, ErrorMessage = ValidationMessages.Email),
        Description("Adresse à mettre en copie (facultatif)")] string? Cc,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(998, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Objet du message")] string Subject,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Corps du message")] string Body,
    [property: Description("Envoie le corps en HTML plutôt qu'en texte brut")] bool Html = false)
{
    // One address of the usual local@domain.tld shape. No whitespace either, which also keeps
    // CR/LF out of the To and Cc headers.
    public const string EmailPattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";
}

public sealed record SendEmailOutput(
    [property: Description("Identifiant Gmail du message envoyé")] string MessageId,
    [property: Description("Identifiant Gmail de la conversation du message")] string ThreadId);

public sealed class SendEmailReaction(IHttpClientFactory httpFactory, GmailOptions options)
    : Reaction<SendEmailParams, SendEmailOutput>
{
    private readonly GmailHttp gmail = new(httpFactory, options);

    public override string Type => "gmail.send_email";

    public override string Description => "Envoie un e-mail depuis le compte Gmail connecté.";

    protected override async Task<SendEmailOutput> ExecuteAsync(SendEmailParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var token = await gmail.ResolveTokenAsync(ctx.Connection, ct);

        // Gmail's send call takes no idempotency key, so a timeout after Gmail accepted the message
        // can send it twice on retry. The engine's retry is still the better default than dropping it.
        var sent = await gmail.PostAsync<GmailSent>($"{gmail.UserUrl}messages/send", new { raw = Encode(parameters) }, token, ct);
        if (string.IsNullOrEmpty(sent.Id))
        {
            throw new TransientNodeException("Gmail accepted the message but returned no id.");
        }
        return new SendEmailOutput(sent.Id, sent.ThreadId ?? "");
    }

    /// <summary>The RFC 2822 message in Gmail's base64url: + and / swapped for - and _, no padding.</summary>
    private static string Encode(SendEmailParams parameters)
    {
        var message = new StringBuilder();
        message.Append("To: ").Append(parameters.To).Append("\r\n");
        if (!string.IsNullOrEmpty(parameters.Cc))
        {
            message.Append("Cc: ").Append(parameters.Cc).Append("\r\n");
        }
        // A line break in the subject would start a new header (a forged Bcc, say): flatten it.
        var subject = parameters.Subject.Replace("\r", " ").Replace("\n", " ");
        message.Append("Subject: ").Append(subject).Append("\r\n");
        message.Append("MIME-Version: 1.0\r\n");
        message.Append("Content-Type: ").Append(parameters.Html ? "text/html" : "text/plain").Append("; charset=UTF-8\r\n");
        message.Append("\r\n");
        message.Append(parameters.Body);

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(message.ToString()))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}

internal sealed record GmailSent(string Id, string? ThreadId);
