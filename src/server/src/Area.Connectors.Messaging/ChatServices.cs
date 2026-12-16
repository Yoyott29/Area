using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record MatrixParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Identifiant du salon, par exemple !abc:matrix.org")] string RoomId,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message")] string Text);

public sealed class MatrixSendMessage(IHttpClientFactory f) : Reaction<MatrixParams, SentIdOutput>
{
    public override string Type => "matrix.send_message";
    public override string Description => "Envoie un message dans un salon Matrix.";

    protected override async Task<SentIdOutput> ExecuteAsync(MatrixParams p, ReactionContext ctx, CancellationToken ct)
    {
        var home = Msg.Base(await Credentials.ReadAsync(ctx.Connection, "homeserver_url", ct), "homeserver URL");
        var token = await Credentials.ReadAsync(ctx.Connection, "access_token", ct);
        // The transaction id makes a retried send idempotent on the homeserver.
        var url = $"{home}/_matrix/client/v3/rooms/{Uri.EscapeDataString(p.RoomId)}/send/m.room.message/{Uri.EscapeDataString(ctx.IdempotencyKey)}";
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Put, url,
            new { msgtype = "m.text", body = p.Text }, ct, ConnectorHttp.Bearer(token), "Matrix");
        return new SentIdOutput(r.Str("event_id"));
    }
}

public sealed record ZulipParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Nom du canal (stream)")] string Stream,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Sujet de la conversation")] string Topic,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Contenu du message (Markdown)")] string Content);

public sealed class ZulipSendStreamMessage(IHttpClientFactory f) : Reaction<ZulipParams, SentIdOutput>
{
    public override string Type => "zulip.send_stream_message";
    public override string Description => "Envoie un message dans un canal Zulip.";

    protected override async Task<SentIdOutput> ExecuteAsync(ZulipParams p, ReactionContext ctx, CancellationToken ct)
    {
        var site = Msg.Base(await Credentials.ReadAsync(ctx.Connection, "site_url", ct), "Zulip site URL");
        var email = await Credentials.ReadAsync(ctx.Connection, "bot_email", ct);
        var key = await Credentials.ReadAsync(ctx.Connection, "api_key", ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, site + "/api/v1/messages")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["type"] = "stream", ["to"] = p.Stream, ["topic"] = p.Topic, ["content"] = p.Content,
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{email}:{key}")));
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), request, ct, "Zulip");
        return new SentIdOutput(r.Str("id"));
    }
}

public sealed record PagerDutyParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(1024, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Résumé de l'incident")] string Summary,
    [property: AllowedValues("critical", "error", "warning", "info"), DefaultValue("error"), Description("Sévérité")] string Severity = "error",
    [property: DefaultValue("AREA"), Description("Origine de l'incident (machine ou service)")] string Source = "AREA");

public sealed class PagerDutyTriggerIncident(IHttpClientFactory f) : Reaction<PagerDutyParams, SentIdOutput>
{
    public override string Type => "pagerduty.trigger_incident";
    public override string Description => "Déclenche un incident PagerDuty (Events API v2).";

    protected override async Task<SentIdOutput> ExecuteAsync(PagerDutyParams p, ReactionContext ctx, CancellationToken ct)
    {
        var key = await Credentials.ReadAsync(ctx.Connection, "routing_key", ct);
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, "https://events.pagerduty.com/v2/enqueue", new
        {
            routing_key = key,
            event_action = "trigger",
            dedup_key = ctx.IdempotencyKey,
            payload = new { summary = p.Summary, source = string.IsNullOrWhiteSpace(p.Source) ? "AREA" : p.Source, severity = p.Severity },
        }, ct, service: "PagerDuty");
        return new SentIdOutput(r.Str("dedup_key"));
    }
}
