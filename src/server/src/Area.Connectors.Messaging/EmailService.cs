using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;

namespace Area.Connectors.Messaging;

public sealed record SendEmailParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), EmailAddress(ErrorMessage = ValidationMessages.Email), Description("Adresse du destinataire")] string To,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Objet du message")] string Subject,
    [property: Required(ErrorMessage = ValidationMessages.Required), DataType(DataType.MultilineText), Description("Corps du message")] string Body,
    [property: DefaultValue(false), Description("Envoyer le corps comme du HTML")] bool Html = false);

public sealed class SendEmailSmtp(IConfiguration config) : Reaction<SendEmailParams, SentOutput>
{
    public override string Type => "email.send_email_smtp";
    public override string Description => "Envoie un e-mail par le serveur SMTP de la plateforme.";

    protected override async Task<SentOutput> ExecuteAsync(SendEmailParams p, ReactionContext ctx, CancellationToken ct)
    {
        var host = config["SMTP_HOST"];
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new PermanentNodeException("smtp_not_configured", "The server has no SMTP host configured (SMTP_HOST).");
        }
        var port = int.TryParse(config["SMTP_PORT"], out var n) && n > 0 ? n : 587;
        var user = config["SMTP_USERNAME"];
        var from = config["SMTP_FROM"] is { Length: > 0 } f ? f : user;
        if (string.IsNullOrWhiteSpace(from))
        {
            throw new PermanentNodeException("smtp_not_configured", "The server has no sender address configured (SMTP_FROM).");
        }

        var message = new MimeMessage();
        try
        {
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(p.To));
        }
        catch (ParseException)
        {
            throw new PermanentNodeException("invalid_address", "The sender or recipient address is not valid.");
        }
        message.Subject = p.Subject.ReplaceLineEndings(" ");
        message.Body = new TextPart(p.Html ? "html" : "plain") { Text = p.Body };

        using var client = new SmtpClient();
        try
        {
            await client.ConnectAsync(host, port, port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable, ct);
            if (!string.IsNullOrEmpty(user))
            {
                await client.AuthenticateAsync(user, config["SMTP_PASSWORD"] ?? "", ct);
            }
            await client.SendAsync(message, ct);
            await client.DisconnectAsync(true, ct);
        }
        catch (AuthenticationException)
        {
            throw new PermanentNodeException("smtp_auth_failed", "The SMTP server refused the configured credentials.");
        }
        catch (Exception e) when (e is SmtpCommandException or SmtpProtocolException or System.Net.Sockets.SocketException or IOException or TimeoutException)
        {
            throw new TransientNodeException("The SMTP server could not deliver the message.");
        }
        return new SentOutput("sent");
    }
}
