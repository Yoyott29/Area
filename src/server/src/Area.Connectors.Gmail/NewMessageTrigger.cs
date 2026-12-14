using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Gmail;

public sealed record NewMessageParams(
    [property: StringLength(1000, ErrorMessage = ValidationMessages.MaxLength),
        Description("Recherche Gmail, par exemple from:alice@example.com is:unread")] string? Query = null,
    [property: Range(1, 50, ErrorMessage = ValidationMessages.Range), Description("Nombre de messages récents correspondants examinés à chaque vérification")] int MaxResults = 10);

public sealed record NewMessageOutput(
    [property: Description("Identifiant Gmail du message")] string MessageId,
    [property: Description("Identifiant Gmail de la conversation du message")] string ThreadId,
    [property: Description("En-tête From du message (expéditeur)")] string From,
    [property: Description("En-tête To du message (destinataire)")] string To,
    [property: Description("Objet du message")] string Subject,
    [property: Description("Court extrait du corps du message, en texte brut")] string Snippet,
    [property: Description("Heure de réception du message par Gmail, en UTC, au format ISO 8601")] string ReceivedAt,
    [property: Description("Libellés Gmail du message, par exemple INBOX, UNREAD")] IReadOnlyList<string> LabelIds);

/// <summary>
/// What the trigger remembers between polls. Gmail ids are opaque and do not sort, so the cursor is
/// the newest receive time seen, plus the ids that share that exact millisecond, which the next
/// poll must not fire again.
/// </summary>
internal sealed record GmailCursor(long NewestSeenMs, IReadOnlyList<string> SeenIds);

public sealed class NewMessageTrigger(IHttpClientFactory httpFactory, GmailOptions options)
    : Trigger<NewMessageParams, NewMessageOutput>
{
    private readonly GmailHttp gmail = new(httpFactory, options);

    public override string Type => "gmail.new_message";

    public override string Description => "Se déclenche quand un nouveau message arrive dans la boîte, filtré au besoin par une recherche Gmail.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewMessageParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var token = await gmail.ResolveTokenAsync(ctx.Connection, ct);
        var cursor = ReadCursor(ctx.Cursor);

        var listUrl = $"{gmail.UserUrl}messages?maxResults={parameters.MaxResults.ToString(CultureInfo.InvariantCulture)}";
        if (!string.IsNullOrWhiteSpace(parameters.Query))
        {
            listUrl += "&q=" + Uri.EscapeDataString(parameters.Query);
        }
        var list = await gmail.GetAsync<GmailList>(listUrl, token, ct);

        // The list carries no date, so each candidate is read once (metadata only, a few hundred
        // bytes). The ids already in the cursor are known to sit at the newest timestamp and are
        // skipped. At most max_results reads per poll, far below Gmail's per-user quota.
        var messages = new List<GmailMessage>();
        foreach (var reference in list!.Messages ?? [])
        {
            if (string.IsNullOrEmpty(reference.Id))
            {
                throw new TransientNodeException("Gmail listed a message without an id.");
            }
            if (cursor is not null && cursor.SeenIds.Contains(reference.Id))
            {
                continue;
            }
            var url = $"{gmail.UserUrl}messages/{Uri.EscapeDataString(reference.Id)}"
                      + "?format=metadata&metadataHeaders=From&metadataHeaders=To&metadataHeaders=Subject";
            // A message deleted between the list and the read is no longer news: skip it, do not fail the poll.
            if (await gmail.GetAsync<GmailMessage>(url, token, ct, notFoundIsNull: true) is { } message)
            {
                messages.Add(message);
            }
        }

        var dated = messages.Select(m => (Message: m, Ms: ReceivedMs(m))).ToList();
        return cursor is null ? FirstPoll(dated) : NextPoll(dated, cursor);
    }

    /// <summary>
    /// Stores where the inbox stands and fires for nothing: the messages already there predate the
    /// workflow that asked to be told about new mail, so answering now would reply to a request nobody
    /// made. Everything present at that moment counts as seen, newest millisecond included.
    /// </summary>
    private static PollResult FirstPoll(List<(GmailMessage Message, long Ms)> dated)
    {
        if (dated.Count == 0)
        {
            // Empty mailbox: 0 lets the first real message fire at the next poll.
            return new PollResult([], WriteCursor(new GmailCursor(0, [])));
        }

        var newestMs = dated.Max(d => d.Ms);
        var seen = dated.Where(d => d.Ms == newestMs).Select(d => d.Message.Id).ToList();
        return new PollResult([], WriteCursor(new GmailCursor(newestMs, seen)));
    }

    private static PollResult NextPoll(List<(GmailMessage Message, long Ms)> dated, GmailCursor cursor)
    {
        // Seen ids were never read, so everything here is unseen: newer, or a late twin of the newest.
        var fresh = dated.Where(d => d.Ms >= cursor.NewestSeenMs).OrderBy(d => d.Ms).ToList();
        if (fresh.Count == 0)
        {
            return new PollResult([], WriteCursor(cursor));
        }

        var newestMs = fresh[^1].Ms;
        var atNewest = fresh.Where(d => d.Ms == newestMs).Select(d => d.Message.Id);
        var seen = newestMs == cursor.NewestSeenMs ? cursor.SeenIds.Concat(atNewest).Distinct().ToList() : atNewest.ToList();

        var events = fresh.Select(d => ToEvent(d.Message, d.Ms)).ToList();
        return new PollResult(events, WriteCursor(new GmailCursor(newestMs, seen)));
    }

    private static TriggerEvent ToEvent(GmailMessage message, long ms) =>
        Event(message.Id, new NewMessageOutput(
            message.Id,
            message.ThreadId ?? "",
            Header(message, "From"),
            Header(message, "To"),
            Header(message, "Subject"),
            message.Snippet ?? "",
            DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            message.LabelIds ?? []));

    private static string Header(GmailMessage message, string name) =>
        message.Payload?.Headers?.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

    // internalDate is a string of epoch milliseconds; anything else means the answer is not what we expect.
    private static long ReceivedMs(GmailMessage message) =>
        !string.IsNullOrEmpty(message.Id)
        && long.TryParse(message.InternalDate, NumberStyles.None, CultureInfo.InvariantCulture, out var ms)
            ? ms
            : throw new TransientNodeException("Gmail returned a message without an id or a valid internalDate.");

    /// <summary>Null on the first poll, and also for a cursor this version cannot read, which then starts over.</summary>
    private static GmailCursor? ReadCursor(JsonElement? cursor)
    {
        if (cursor is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }
        try
        {
            return element.Deserialize<GmailCursor>(NodeJson.Options) is { SeenIds: not null } parsed ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement WriteCursor(GmailCursor cursor) =>
        JsonSerializer.SerializeToElement(cursor, NodeJson.Options);
}

internal sealed record GmailList(IReadOnlyList<GmailReference>? Messages);

internal sealed record GmailReference(string Id, string? ThreadId);

internal sealed record GmailMessage(
    string Id,
    string? ThreadId,
    IReadOnlyList<string>? LabelIds,
    string? Snippet,
    string? InternalDate,
    GmailPayload? Payload);

internal sealed record GmailPayload(IReadOnlyList<GmailHeader>? Headers);

internal sealed record GmailHeader(string Name, string? Value);
