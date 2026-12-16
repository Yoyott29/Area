using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record CatchHookParams;

public sealed record CatchHookOutput(
    [property: Description("Corps JSON reçu (un texte ou un formulaire est reçu sous la forme {text})")] JsonElement Body,
    [property: Description("Date de réception (ISO 8601)")] string ReceivedAt);

public sealed class CatchHook(IWebhookInbox inbox) : Trigger<CatchHookParams, CatchHookOutput>
{
    public override string Type => "webhook.catch_hook";
    public override string Description => "Se déclenche quand une requête arrive sur l'adresse {API}/hooks/{identifiant du workflow}.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromSeconds(60);

    protected override Task<PollResult> PollAsync(CatchHookParams p, TriggerContext ctx, CancellationToken ct)
    {
        var items = inbox.Drain(ctx.AreaId).ToList();
        if (items.Count == 0 && ctx.Manual && inbox.Last(ctx.AreaId) is { } last)
        {
            items.Add(last);
        }
        var events = items.Select(i => Event($"hook:{i.Id}", new CatchHookOutput(i.Body, i.ReceivedAt.ToString("O")))).ToList();
        return Task.FromResult(new PollResult(events, null));
    }
}

public sealed record SendRequestParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Adresse http(s) à appeler")] string Url,
    [property: AllowedValues("POST", "PUT", "PATCH"), DefaultValue("POST"), Description("Méthode HTTP")] string Method = "POST",
    [property: DataType(DataType.MultilineText), Description("Corps de la requête : du JSON, sinon le texte est envoyé sous la forme {\"text\": …}")] string? Body = null);

public sealed record SendRequestOutput(
    [property: Description("Code de statut HTTP de la réponse")] int Status,
    [property: Description("Corps de la réponse (tronqué à 4000 caractères)")] string Body);

public sealed class SendRequest(IHttpClientFactory httpClients) : Reaction<SendRequestParams, SendRequestOutput>
{
    public override string Type => "webhook.send_request";
    public override string Description => "Envoie une requête HTTP avec un corps JSON vers une adresse de votre choix.";

    protected override async Task<SendRequestOutput> ExecuteAsync(SendRequestParams p, ReactionContext ctx, CancellationToken ct)
    {
        var uri = Msg.HttpUrl(p.Url, "request URL");
        if (IsLocal(uri))
        {
            throw new PermanentNodeException("forbidden_host", "Requests to local or private addresses are not allowed.");
        }

        object payload;
        if (string.IsNullOrWhiteSpace(p.Body))
        {
            payload = new { };
        }
        else
        {
            try
            {
                payload = JsonDocument.Parse(p.Body).RootElement.Clone();
            }
            catch (JsonException)
            {
                payload = new { text = p.Body };
            }
        }

        using var request = new HttpRequestMessage(new HttpMethod(p.Method), uri)
        {
            Content = new StringContent(payload is JsonElement e ? e.GetRawText() : JsonSerializer.Serialize(payload, ConnectorHttp.WebJson),
                System.Text.Encoding.UTF8, "application/json"),
        };
        using var response = await ConnectorHttp.SendAsync(Msg.Client(httpClients), request, ct, "The target server");
        var text = await response.Content.ReadAsStringAsync(ct);
        return new SendRequestOutput((int)response.StatusCode, text.Length > 4000 ? text[..4000] : text);
    }

    private static bool IsLocal(Uri uri)
    {
        var host = uri.IdnHost;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || !host.Contains('.') && !IPAddress.TryParse(host, out _))
        {
            return true;
        }
        if (!IPAddress.TryParse(host, out var ip))
        {
            return false;
        }
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal)
        {
            return true;
        }
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] is 10 or 0 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168);
    }
}
