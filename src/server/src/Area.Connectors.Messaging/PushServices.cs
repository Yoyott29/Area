using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record PushbulletParams(
    [property: Description("Titre de la notification")] string? Title,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte de la notification")] string Body);

public sealed class PushbulletPushNote(IHttpClientFactory f) : Reaction<PushbulletParams, SentIdOutput>
{
    public override string Type => "pushbullet.push_note";
    public override string Description => "Envoie une note sur tous les appareils liés au compte Pushbullet.";

    protected override async Task<SentIdOutput> ExecuteAsync(PushbulletParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "access_token", ct);
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, "https://api.pushbullet.com/v2/pushes",
            new { type = "note", title = p.Title ?? "", body = p.Body }, ct, req => req.Headers.Add("Access-Token", token), "Pushbullet");
        return new SentIdOutput(r.Str("iden"));
    }
}

public sealed record GotifyParams(
    [property: Description("Titre du message")] string? Title,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Texte du message")] string Message,
    [property: Range(0, 10, ErrorMessage = ValidationMessages.Range), DefaultValue(5), Description("Priorité de 0 à 10")] int Priority = 5);

public sealed class GotifyPushMessage(IHttpClientFactory f) : Reaction<GotifyParams, SentIdOutput>
{
    public override string Type => "gotify.push_message";
    public override string Description => "Envoie un message push par votre serveur Gotify.";

    protected override async Task<SentIdOutput> ExecuteAsync(GotifyParams p, ReactionContext ctx, CancellationToken ct)
    {
        var server = Msg.Base(await Credentials.ReadAsync(ctx.Connection, "server_url", ct), "Gotify server URL");
        var token = await Credentials.ReadAsync(ctx.Connection, "app_token", ct);
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, server + "/message",
            new { title = p.Title ?? "", message = p.Message, priority = p.Priority }, ct, req => req.Headers.Add("X-Gotify-Key", token), "Gotify");
        return new SentIdOutput(r.Str("id"));
    }
}

public sealed record WebexParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Identifiant de l'espace Webex (roomId)")] string RoomId,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Message au format Markdown")] string Markdown);

public sealed class WebexSendMessage(IHttpClientFactory f) : Reaction<WebexParams, SentIdOutput>
{
    public override string Type => "webex.send_message";
    public override string Description => "Envoie un message dans un espace Webex avec un bot.";

    protected override async Task<SentIdOutput> ExecuteAsync(WebexParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "bot_token", ct);
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, "https://webexapis.com/v1/messages",
            new { roomId = p.RoomId, markdown = p.Markdown }, ct, ConnectorHttp.Bearer(token), "Webex");
        return new SentIdOutput(r.Str("id"));
    }
}
