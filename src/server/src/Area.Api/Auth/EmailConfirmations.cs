using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Area.Api.Auth;

/// <summary>
/// Settings of the account e-mails, read from "Area:Mail" (Area__Mail__Host in an environment variable).
/// With no Host, no mail leaves the server: the confirmation link is written to the server log instead,
/// so a fresh clone can still confirm an account.
/// </summary>
public sealed class AccountMailOptions
{
    public const string Section = "Area:Mail";

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>The sender address; the Username when empty.</summary>
    public string? From { get; set; }

    /// <summary>STARTTLS, on by default (Gmail, Outlook and most providers require it on port 587).</summary>
    public bool EnableSsl { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>Sends the e-mails of the account itself (not the gmail.* reactions, which act for a user).</summary>
public interface IAccountMailer
{
    Task SendConfirmationAsync(string email, string link, CancellationToken ct);
}

public sealed class SmtpAccountMailer(IOptions<AccountMailOptions> options, ILogger<SmtpAccountMailer> logger) : IAccountMailer
{
    public async Task SendConfirmationAsync(string email, string link, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            logger.LogWarning("Area:Mail:Host is empty, no mail sent. Confirmation link for {Email}: {Link}", email, link);
            return;
        }

        using var client = new SmtpClient(settings.Host, settings.Port) { EnableSsl = settings.EnableSsl };
        if (!string.IsNullOrEmpty(settings.Username))
        {
            client.Credentials = new NetworkCredential(settings.Username, settings.Password);
        }

        using var message = new MailMessage(settings.From ?? settings.Username ?? "no-reply@area.local", email)
        {
            Subject = "AREA: confirm your e-mail address / confirmez votre adresse e-mail",
            Body = $"""
                Welcome to AREA. Open this link to confirm your address (valid for 24 hours):
                {link}

                Bienvenue sur AREA. Ouvrez ce lien pour confirmer votre adresse (valable 24 heures) :
                {link}
                """,
        };
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>
/// The "confirm your e-mail" links. The token travels only in the mail; the database keeps its SHA-256,
/// so a dump cannot confirm anything. A token works once and for 24 hours; asking again sends a new one.
/// </summary>
public sealed class EmailConfirmations(AreaDb db, IAccountMailer mailer, TimeProvider clock, ILogger<EmailConfirmations> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>Stores a new token for the user and mails the link. A mail that fails is logged, not thrown:
    /// the account exists and the user can ask for another link.</summary>
    /// <param name="user">The account the link is sent to.</param>
    /// <param name="apiBaseUrl">The public address of this API, which the link points to.</param>
    /// <param name="ct">Cancels the save of the token and the mail that follows it.</param>
    public async Task SendAsync(User user, string apiBaseUrl, CancellationToken ct)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        db.EmailConfirmations.Add(new EmailConfirmation
        {
            TokenHash = Hash(token),
            UserId = user.Id,
            ExpiresAt = clock.GetUtcNow() + Lifetime,
        });
        await db.SaveChangesAsync(ct);

        var link = $"{apiBaseUrl.TrimEnd('/')}/auth/confirm?token={token}";
        try
        {
            await mailer.SendConfirmationAsync(user.Email, link, ct);
        }
        catch (Exception exception) when (exception is SmtpException or InvalidOperationException or IOException)
        {
            logger.LogWarning(exception, "The confirmation mail to user {UserId} could not be sent.", user.Id);
        }
    }

    /// <summary>Confirms the account the token belongs to. False when the token is unknown, used or expired.</summary>
    public async Task<bool> ConfirmAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var now = clock.GetUtcNow();
        var hash = Hash(token);
        var row = await db.EmailConfirmations.SingleOrDefaultAsync(c => c.TokenHash == hash, ct);
        if (row is null || row.UsedAt is not null || row.ExpiresAt <= now)
        {
            return false;
        }

        var user = await db.Users.SingleAsync(u => u.Id == row.UserId, ct);
        row.UsedAt = now;
        user.EmailConfirmedAt ??= now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
