using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Slack;

public sealed record NewMessageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(SlackIds.ChannelPattern, ErrorMessage = SlackIds.ChannelMessage),
        Description("Identifiant du canal Slack à surveiller, par exemple C0123456789 : celui du « Copier le lien » du canal, le nom du canal n'est pas accepté")] string ChannelId,
    [property: Range(1, 50, ErrorMessage = ValidationMessages.Range),
        Description("Nombre de messages récents examinés à chaque vérification")] int MaxMessages = 10,
    [property: Description("Vrai pour déclencher aussi sur les messages de bots ; faux par défaut, ce qui évite que deux automatisations se répondent sans fin")] bool IncludeBots = false);

public sealed record NewMessageOutput(
    [property: Description("Identifiant du canal Slack")] string ChannelId,
    [property: Description("Horodatage Slack du message, son identifiant dans le canal")] string MessageTs,
    [property: Description("Identifiant Slack de l'auteur, vide pour un message de bot sans utilisateur")] string UserId,
    [property: Description("Texte du message")] string Text,
    [property: Description("Horodatage du message qui ouvre le fil, absent hors d'un fil")] string? ThreadTs,
    [property: Description("Date d'envoi du message, en UTC, au format ISO 8601")] string PostedAt);

/// <summary>
/// What the trigger remembers between polls: the newest timestamp seen, as the string Slack sent, and every
/// timestamp at exactly that value, which the next poll must not fire again.
/// </summary>
internal sealed record SlackCursor(string NewestSeenTs, IReadOnlyList<string> SeenTs);

public sealed class NewMessageTrigger(IHttpClientFactory httpFactory) : Trigger<NewMessageParams, NewMessageOutput>
{
    private readonly SlackHttp slack = new(httpFactory);

    public override string Type => "slack.new_message";

    public override string Description => "Se déclenche quand un nouveau message apparaît dans un canal Slack.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewMessageParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var token = await SlackHttp.ResolveTokenAsync(ctx.Connection, ct);
        var cursor = ReadCursor(ctx.Cursor);

        // One call per poll. A channel that gets more than max_messages new messages between two polls loses
        // the oldest of them: raise max_messages for those.
        var history = await slack.HistoryAsync(parameters.ChannelId, parameters.MaxMessages, cursor?.NewestSeenTs, token, ct);

        var dated = history.Messages!.Select(message => (Message: message, Ts: Parse(message.Ts))).ToList();
        return cursor is null ? FirstPoll(dated, parameters) : NextPoll(dated, cursor, parameters);
    }

    /// <summary>
    /// Fires at most the newest message and records where the channel stands: the newest timestamp, and every
    /// message at that value. An empty channel stores a zero cursor, so its first message fires.
    /// </summary>
    private static PollResult FirstPoll(List<(SlackMessage Message, decimal Ts)> dated, NewMessageParams parameters)
    {
        if (dated.Count == 0)
        {
            return new PollResult([], WriteCursor(new SlackCursor("0", [])));
        }

        // Bot messages move the cursor like any other, so that turning include_bots on later does not
        // fire the ones that were already there.
        var newest = dated.Max(d => d.Ts);
        var seen = dated.Where(d => d.Ts == newest).Select(d => d.Message.Ts!).Distinct().ToList();

        var first = dated.Where(d => Wanted(d.Message, parameters)).OrderByDescending(d => d.Ts).Take(1)
            .Select(d => ToEvent(d.Message, d.Ts, parameters))
            .ToList();
        return new PollResult(first, WriteCursor(new SlackCursor(dated.First(d => d.Ts == newest).Message.Ts!, seen)));
    }

    private static PollResult NextPoll(List<(SlackMessage Message, decimal Ts)> dated, SlackCursor cursor, NewMessageParams parameters)
    {
        var newestSeen = Parse(cursor.NewestSeenTs);
        var seenAtNewest = cursor.SeenTs.Select(Parse).ToHashSet();

        // Newer than the cursor, or a late twin of the newest timestamp that the cursor has not listed.
        var fresh = dated
            .Where(d => d.Ts > newestSeen || (d.Ts == newestSeen && !seenAtNewest.Contains(d.Ts)))
            .OrderBy(d => d.Ts)
            .ToList();
        if (fresh.Count == 0)
        {
            return new PollResult([], WriteCursor(cursor));
        }

        var newest = fresh[^1].Ts;
        var atNewest = fresh.Where(d => d.Ts == newest).Select(d => d.Message.Ts!).Distinct();
        var seen = newest == newestSeen ? cursor.SeenTs.Concat(atNewest).Distinct().ToList() : atNewest.ToList();

        // A skipped bot message still moves the cursor on, it just fires nothing.
        var events = fresh.Where(d => Wanted(d.Message, parameters)).Select(d => ToEvent(d.Message, d.Ts, parameters)).ToList();
        return new PollResult(events, WriteCursor(new SlackCursor(fresh[^1].Message.Ts!, seen)));
    }

    // Any message carrying a bot_id is a bot's, with or without a user: the bot user a Slack app posts as has both.
    private static bool Wanted(SlackMessage message, NewMessageParams parameters) =>
        parameters.IncludeBots || string.IsNullOrEmpty(message.BotId);

    // Slack gives no stable id per message beyond its ts, so the ts is the key the engine dedups on. An edited
    // message keeps its ts: an edit is not a new event.
    private static TriggerEvent ToEvent(SlackMessage message, decimal ts, NewMessageParams parameters) =>
        Event(message.Ts!, new NewMessageOutput(
            parameters.ChannelId,
            message.Ts!,
            message.User ?? "",
            message.Text ?? "",
            string.IsNullOrEmpty(message.ThreadTs) ? null : message.ThreadTs,
            PostedAt(ts)));

    private static string PostedAt(decimal ts) =>
        DateTime.UnixEpoch.AddTicks((long)(ts * TimeSpan.TicksPerSecond))
            .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    // A Slack ts is epoch seconds with a decimal fraction ("1700000000.000100" is 1 700 000 000 s plus 100 µs),
    // not milliseconds: it is read as a decimal, which compares exactly where a double would not.
    private static decimal Parse(string? ts) =>
        decimal.TryParse(ts, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) && value >= 0
            ? value
            : throw new TransientNodeException("Slack returned a message without a valid ts.");

    /// <summary>Null on the first poll, and also for a cursor this version cannot read, which then starts over.</summary>
    private static SlackCursor? ReadCursor(JsonElement? cursor)
    {
        if (cursor is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }
        try
        {
            return element.Deserialize<SlackCursor>(NodeJson.Options) is { NewestSeenTs: not null, SeenTs: not null } parsed
                && decimal.TryParse(parsed.NewestSeenTs, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _)
                && parsed.SeenTs.All(ts => decimal.TryParse(ts, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _))
                ? parsed
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement WriteCursor(SlackCursor cursor) =>
        JsonSerializer.SerializeToElement(cursor, NodeJson.Options);
}
