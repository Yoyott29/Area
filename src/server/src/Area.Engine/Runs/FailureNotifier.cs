using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Area.Core.Workflows;
using Area.Infrastructure;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Area.Engine.Runs;

/// <summary>A failed step as the failure email lists it.</summary>
public sealed record FailedStep(string NodeId, string NodeType, string? ErrorCode, string? Message);

/// <summary>
/// settings.notifyOnFailure: emails the area's owner when a run ends failed or a poll is
/// dead-lettered. Over SMTP when SMTP_HOST is set, else through the user's Gmail connection, else
/// only a warning in the log. The attempt is recorded as the run step "notify" (core.notify).
/// Never throws: a notification problem must not change the run.
/// </summary>
public sealed class FailureNotifier(
    IServiceScopeFactory scopes,
    INodeRegistry registry,
    IConfiguration configuration,
    IHttpClientFactory httpClients,
    TimeProvider clock,
    ILogger<FailureNotifier> logger)
{
    public const string HttpClientName = "engine-notify";
    public const string StepId = "notify";
    public const string StepType = "core.notify";

    private const string GmailSendUrl = "https://gmail.googleapis.com/gmail/v1/users/me/messages/send";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public async Task NotifyAsync(IClaimedRun claimed, QueuedRun run, IReadOnlyList<FailedStep> failed, CancellationToken ct)
    {
        var startedAt = clock.GetUtcNow();
        string? to = null;
        string? channel = null;
        Failure? failure = null;
        try
        {
            using var timeout = new CancellationTokenSource(Limit, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);

            to = await OwnerEmailAsync(run.UserId, linked.Token);
            if (string.IsNullOrWhiteSpace(to))
            {
                throw new PermanentNodeException("notify_failed", "The account has no email address to notify.");
            }

            var message = Build(run, failed, to, startedAt);
            if (!string.IsNullOrWhiteSpace(configuration["SMTP_HOST"]))
            {
                channel = "smtp";
                await SendSmtpAsync(message, linked.Token);
            }
            else
            {
                channel = "gmail";
                await SendGmailAsync(run.UserId, message, linked.Token);
            }
            logger.LogInformation("Run {RunId}: failure email sent to the owner of area {AreaId} via {Channel}.", run.RunId, run.AreaId, channel);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            failure = exception switch
            {
                PermanentNodeException { Code: "not_connected" } => new Failure("notify_unavailable",
                    "No SMTP server is configured (SMTP_HOST) and no Gmail account is connected: the failure email could not be sent.", true),
                PermanentNodeException p => new Failure(p.Code, p.Message, true),
                OperationCanceledException => new Failure("timeout", $"Sending the failure email took more than {Limit.TotalSeconds:0} s.", false),
                _ => new Failure("notify_failed", $"The failure email could not be sent: {exception.Message}", false),
            };
            logger.LogWarning(exception, "Run {RunId}: failure email of area {AreaId} not sent ({Code}).", run.RunId, run.AreaId, failure.Code);
        }

        try
        {
            var used = failure?.Code == "notify_unavailable" ? null : channel;
            var output = JsonSerializer.SerializeToElement(new { channel = used, to });
            var input = JsonSerializer.SerializeToElement(new { to, failed_steps = failed.Select(f => f.NodeId).ToArray() });
            // A workflow node may itself be called "notify": its step must not be overwritten.
            var id = WorkflowDefinition.NodeIds(run.Definition).Contains(StepId) ? "$" + StepId : StepId;
            await claimed.RecordReactionAsync(new ReactionStep(id, StepType, 1, input, output, failure, startedAt), clock.GetUtcNow(), ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Run {RunId}: the notify step could not be recorded.", run.RunId);
        }
    }

    private async Task<string?> OwnerEmailAsync(Guid userId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
        return await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(ct);
    }

    private async Task SendSmtpAsync(MimeMessage message, CancellationToken ct)
    {
        var host = configuration["SMTP_HOST"]!.Trim();
        var port = int.TryParse(configuration["SMTP_PORT"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 587;
        var username = configuration["SMTP_USERNAME"];
        var password = configuration["SMTP_PASSWORD"];
        var from = FirstNonEmpty(configuration["SMTP_FROM"], username) ?? "area@localhost";
        message.From.Clear();
        message.From.Add(MailboxAddress.TryParse(from, out var mailbox) ? mailbox : new MailboxAddress("AREA", "area@localhost"));

        using var smtp = new SmtpClient { Timeout = (int)Limit.TotalMilliseconds };
        try
        {
            // Auto: TLS on connect for 465, STARTTLS when the server offers it otherwise.
            await smtp.ConnectAsync(host, port, SecureSocketOptions.Auto, ct);
            if (!string.IsNullOrWhiteSpace(username))
            {
                await smtp.AuthenticateAsync(username, password ?? "", ct);
            }
            await smtp.SendAsync(message, ct);
            await smtp.DisconnectAsync(true, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new PermanentNodeException("smtp_error", $"The SMTP server refused the failure email: {e.Message}");
        }
    }

    private async Task SendGmailAsync(Guid userId, MimeMessage message, CancellationToken ct)
    {
        var token = await StoredConnection.For(scopes, registry, userId, "gmail").GetAccessTokenAsync(ct);

        using var buffer = new MemoryStream();
        await message.WriteToAsync(buffer, ct);
        var raw = Convert.ToBase64String(buffer.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');

        await ConnectorHttp.SendJsonAsync(httpClients.CreateClient(HttpClientName), HttpMethod.Post, GmailSendUrl,
            new { raw }, ct, ConnectorHttp.Bearer(token), "Gmail");
    }

    private MimeMessage Build(QueuedRun run, IReadOnlyList<FailedStep> failed, string to, DateTimeOffset at)
    {
        var name = string.IsNullOrWhiteSpace(run.AreaName) ? "AREA" : run.AreaName;
        var link = $"{WebUrl()}/workflows/{run.AreaId}";
        var when = at.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Your workflow \"{name}\" failed on {when}.\n\n")
            .Append("Failed steps:\n");
        foreach (var step in failed)
        {
            text.Append(CultureInfo.InvariantCulture, $"- {step.NodeId} ({step.NodeType}): {step.ErrorCode ?? "error"} - {step.Message}\n");
        }
        if (failed.Count == 0)
        {
            text.Append("- (no step detail)\n");
        }
        text.Append(CultureInfo.InvariantCulture, $"\nOpen the workflow: {link}\n");

        var rows = new StringBuilder();
        foreach (var step in failed)
        {
            rows.Append("<tr>")
                .Append(Cell(step.NodeId, mono: true))
                .Append(Cell(step.NodeType, mono: true))
                .Append(Cell(step.ErrorCode ?? "error", mono: true))
                .Append(Cell(step.Message ?? "", mono: false))
                .Append("</tr>");
        }
        var html = $"""
            <!DOCTYPE html>
            <html><body style="font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;color:#1f2937;line-height:1.5">
            <h2 style="margin:0 0 8px">Workflow « {Html(name)} » failed</h2>
            <p style="margin:0 0 16px;color:#4b5563">{Html(when)}</p>
            <table style="border-collapse:collapse;width:100%;font-size:14px">
            <thead><tr>
            <th align="left" style="border-bottom:2px solid #e5e7eb;padding:6px 8px">Node</th>
            <th align="left" style="border-bottom:2px solid #e5e7eb;padding:6px 8px">Type</th>
            <th align="left" style="border-bottom:2px solid #e5e7eb;padding:6px 8px">Error</th>
            <th align="left" style="border-bottom:2px solid #e5e7eb;padding:6px 8px">Message</th>
            </tr></thead>
            <tbody>{rows}</tbody>
            </table>
            <p style="margin:20px 0"><a href="{Html(link)}" style="background:#4f46e5;color:#ffffff;padding:10px 16px;border-radius:6px;text-decoration:none">Open the workflow</a></p>
            <p style="color:#6b7280;font-size:12px">You get this email because "notify on failure" is on for this workflow.</p>
            </body></html>
            """;

        var message = new MimeMessage();
        message.To.Add(MailboxAddress.TryParse(to, out var address) ? address : new MailboxAddress(to, to));
        message.Subject = $"[AREA] Workflow « {name.Replace('\r', ' ').Replace('\n', ' ')} » failed";
        message.Body = new BodyBuilder { TextBody = text.ToString(), HtmlBody = html }.ToMessageBody();
        return message;
    }

    private string WebUrl() =>
        (FirstNonEmpty(configuration["PUBLIC_WEB_URL"]) ?? "http://localhost:8081").TrimEnd('/');

    private static string Cell(string value, bool mono) =>
        $"<td style=\"border-bottom:1px solid #e5e7eb;padding:6px 8px;vertical-align:top{(mono ? ";font-family:ui-monospace,monospace" : "")}\">{Html(value)}</td>";

    private static string Html(string value) => WebUtility.HtmlEncode(value);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
