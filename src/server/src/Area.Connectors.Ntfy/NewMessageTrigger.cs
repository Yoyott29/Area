using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Ntfy;

public sealed record NewMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Sujet ntfy à surveiller")] string Topic,
    [property: Description("Adresse d'un autre serveur ntfy ; par défaut, celui de la plateforme")] string? Server = null);

public sealed record NewMessageOutput(
    [property: Description("Texte du message")] string Message,
    [property: Description("Titre du message, vide s'il n'en a pas")] string Title,
    [property: Description("Étiquettes du message")] IReadOnlyList<string> Tags,
    [property: Description("Date d'envoi (ISO 8601)")] string Time);

/// <summary>Polls a ntfy topic; the cursor is the id of the last message seen.</summary>
public sealed class NewMessageTrigger([FromKeyedServices(NtfyConnector.HttpClientKey)] HttpClient http)
    : Trigger<NewMessageParams, NewMessageOutput>
{
    public override string Type => "ntfy.new_message";

    public override string Description => "Se déclenche quand un nouveau message est publié sur un sujet ntfy.";

    protected override async Task<PollResult> PollAsync(NewMessageParams p, TriggerContext ctx, CancellationToken ct)
    {
        if (p.Topic is "." or "..")
        {
            throw new PermanentNodeException("invalid_topic", "The topic cannot be '.' or '..'.");
        }
        var path = Uri.EscapeDataString(p.Topic) + "/json?poll=1&since=";
        var cursorId = ctx.Cursor is { ValueKind: JsonValueKind.String } c ? c.GetString() : null;
        var since = ctx.Manual || string.IsNullOrEmpty(cursorId) ? (ctx.Manual ? "all" : "10m") : cursorId;

        var url = path + Uri.EscapeDataString(since);
        if (!string.IsNullOrWhiteSpace(p.Server))
        {
            if (!Uri.TryCreate(p.Server.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var server) || server.Scheme is not ("http" or "https") || server.UserInfo.Length > 0)
            {
                throw new PermanentNodeException("invalid_server", "The ntfy server must be an absolute http(s) URL without credentials.");
            }
            url = new Uri(server, url).ToString();
        }

        var text = await ConnectorHttp.GetStringAsync(http, url, ct, service: "ntfy");
        var messages = new List<JsonElement>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var e = JsonDocument.Parse(line).RootElement.Clone();
                if (e.Str("event") == "message" && e.Str("id") is { Length: > 0 })
                {
                    messages.Add(e);
                }
            }
            catch (JsonException)
            {
            }
        }
        if (messages.Count == 0)
        {
            return new PollResult([], ctx.Cursor);
        }

        // Newest first, 10 at most; the cursor moves to the newest id.
        var recent = messages.TakeLast(10).Reverse().ToList();
        var events = recent.Select(m => Event(m.Str("id"), new NewMessageOutput(
            m.Str("message"),
            m.Str("title"),
            m.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                ? tags.EnumerateArray().Select(t => t.GetString() ?? "").ToList()
                : [],
            DateTimeOffset.FromUnixTimeSeconds((long)m.Num("time")).ToString("O")))).ToList();
        return new PollResult(events, JsonSerializer.SerializeToElement(messages[^1].Str("id")));
    }
}
