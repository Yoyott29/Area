using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Messaging;

public sealed record TelegramSendParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Identifiant du chat, ou @nom_du_canal")] string ChatId,
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(4096, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Texte du message (4096 caractères maximum)")] string Text,
    [property: AllowedValues("none", "Markdown", "HTML"), DefaultValue("none"), Description("Format du texte")] string ParseMode = "none");

public sealed record TelegramPhotoParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Identifiant du chat, ou @nom_du_canal")] string ChatId,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Adresse https de l'image")] string PhotoUrl,
    [property: Description("Légende de la photo")] string? Caption = null);

internal static class Telegram
{
    public static string Url(string token, string method) => $"https://api.telegram.org/bot{token}/{method}";
}

public sealed class TelegramSendMessage(IHttpClientFactory f) : Reaction<TelegramSendParams, SentIdOutput>
{
    public override string Type => "telegram.send_message";
    public override string Description => "Envoie un message par un bot Telegram.";

    protected override async Task<SentIdOutput> ExecuteAsync(TelegramSendParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "bot_token", ct);
        object body = p.ParseMode == "none"
            ? new { chat_id = p.ChatId, text = p.Text }
            : new { chat_id = p.ChatId, text = p.Text, parse_mode = p.ParseMode };
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, Telegram.Url(token, "sendMessage"), body, ct, service: "Telegram");
        return new SentIdOutput(r.TryGetProperty("result", out var res) ? res.Str("message_id") : "");
    }
}

public sealed class TelegramSendPhoto(IHttpClientFactory f) : Reaction<TelegramPhotoParams, SentIdOutput>
{
    public override string Type => "telegram.send_photo";
    public override string Description => "Envoie une photo (par son adresse) par un bot Telegram.";

    protected override async Task<SentIdOutput> ExecuteAsync(TelegramPhotoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "bot_token", ct);
        var r = await ConnectorHttp.SendJsonAsync(Msg.Client(f), HttpMethod.Post, Telegram.Url(token, "sendPhoto"),
            string.IsNullOrWhiteSpace(p.Caption)
                ? new { chat_id = p.ChatId, photo = p.PhotoUrl }
                : new { chat_id = p.ChatId, photo = p.PhotoUrl, caption = p.Caption }, ct, service: "Telegram");
        return new SentIdOutput(r.TryGetProperty("result", out var res) ? res.Str("message_id") : "");
    }
}

public sealed record TelegramNoParams;

public sealed record TelegramMessageOutput(
    [property: Description("Identifiant du chat")] string ChatId,
    [property: Description("Expéditeur (nom d'utilisateur ou prénom)")] string From,
    [property: Description("Texte du message")] string Text,
    [property: Description("Date d'envoi (ISO 8601)")] string Date);

/// <summary>getUpdates consumes what it returns: the next offset and the last message live in the cursor.</summary>
public sealed class TelegramNewMessage(IHttpClientFactory f) : Trigger<TelegramNoParams, TelegramMessageOutput>
{
    public override string Type => "telegram.new_message";
    public override string Description => "Se déclenche quand le bot Telegram reçoit un message texte.";

    protected override async Task<PollResult> PollAsync(TelegramNoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(ctx.Connection, "bot_token", ct);
        var offset = ctx.Cursor is { ValueKind: JsonValueKind.Object } c ? (long)c.Num("offset") : 0;
        var last = ctx.Cursor is { ValueKind: JsonValueKind.Object } c2 && c2.TryGetProperty("last", out var l) && l.ValueKind == JsonValueKind.Object ? l : (JsonElement?)null;

        var url = Telegram.Url(token, "getUpdates") + $"?limit=10&timeout=0&offset={offset}";
        var r = await ConnectorHttp.GetJsonAsync(Msg.Client(f), url, ct, service: "Telegram");

        var events = new List<TriggerEvent>();
        var next = offset;
        JsonElement? newest = last;
        if (r.TryGetProperty("result", out var updates) && updates.ValueKind == JsonValueKind.Array)
        {
            foreach (var u in updates.EnumerateArray())
            {
                var id = (long)u.Num("update_id");
                next = Math.Max(next, id + 1);
                if (!u.TryGetProperty("message", out var m) || m.Str("text") is not { Length: > 0 } text)
                {
                    continue;
                }
                var chat = m.TryGetProperty("chat", out var ch) ? ch.Str("id") : "";
                var from = m.TryGetProperty("from", out var fr) ? (fr.Str("username") is { Length: > 0 } un ? un : fr.Str("first_name")) : "";
                var date = DateTimeOffset.FromUnixTimeSeconds((long)m.Num("date")).ToString("O");
                events.Add(Event($"telegram:{id}", new TelegramMessageOutput(chat, from, text, date)));
                newest = JsonSerializer.SerializeToElement(new { key = $"telegram:{id}", chat_id = chat, from, text, date });
            }
        }

        if (events.Count == 0 && ctx.Manual && last is { } k)
        {
            events.Add(Event(k.Str("key"), new TelegramMessageOutput(k.Str("chat_id"), k.Str("from"), k.Str("text"), k.Str("date"))));
        }
        var cursor = JsonSerializer.SerializeToElement(new { offset = next, last = newest });
        return new PollResult(events, cursor);
    }
}
