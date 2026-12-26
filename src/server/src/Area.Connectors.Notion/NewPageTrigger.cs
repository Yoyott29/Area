using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Notion;

public sealed record NewPageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(NotionIds.Pattern, ErrorMessage = NotionIds.DatabaseMessage),
        Description("Identifiant de la base de données Notion à surveiller (32 chiffres hexadécimaux, avec ou sans tirets)")] string DatabaseId,
    [property: Range(1, 50, ErrorMessage = ValidationMessages.Range),
        Description("Nombre de pages récemment modifiées examinées à chaque vérification")] int MaxPages = 10);

public sealed record NewPageOutput(
    [property: Description("Identifiant Notion de la page")] string PageId,
    [property: Description("Adresse de la page dans Notion")] string PageUrl,
    [property: Description("Titre de la page, vide si elle n'en a pas")] string Title,
    [property: Description("Identifiant Notion de la base de données qui contient la page")] string DatabaseId,
    [property: Description("Dernière modification de la page, en UTC, au format ISO 8601")] string LastEditedAt,
    [property: Description("Vrai si la page est archivée")] bool Archived);

/// <summary>
/// What the trigger remembers between polls. Notion sorts on last_edited_time, which many pages share,
/// so the cursor is the newest edit time seen (epoch milliseconds) plus the ids of the pages that carry
/// exactly that instant, which the next poll must not fire again.
/// </summary>
internal sealed record NotionCursor(long NewestSeenMs, IReadOnlyList<string> SeenIds);

public sealed class NewPageTrigger(IHttpClientFactory httpFactory) : Trigger<NewPageParams, NewPageOutput>
{
    private readonly NotionHttp notion = new(httpFactory);

    public override string Type => "notion.new_page";

    public override string Description => "Se déclenche quand une nouvelle page apparaît dans une base de données Notion.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewPageParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var token = await NotionHttp.ResolveTokenAsync(ctx.Connection, ct);
        var cursor = ReadCursor(ctx.Cursor);

        // One call per poll, far below Notion's average of about 3 requests per second. A database where more
        // than max_pages pages change between two polls loses the oldest of them: raise max_pages for those.
        var list = await notion.QueryDatabaseAsync(parameters.DatabaseId, parameters.MaxPages, token, ct);

        var dated = list.Results!.Select(page => (Page: page, Ms: EditedMs(page))).ToList();
        return cursor is null ? FirstPoll(dated, parameters) : NextPoll(dated, cursor, parameters);
    }

    /// <summary>
    /// Fires at most the newest page and records where the database stands: every page present counts as
    /// seen, the ones at the newest instant by id. An empty database stores 0, so its first page fires.
    /// </summary>
    private static PollResult FirstPoll(List<(NotionPage Page, long Ms)> dated, NewPageParams parameters)
    {
        if (dated.Count == 0)
        {
            return new PollResult([], WriteCursor(new NotionCursor(0, [])));
        }

        var newestMs = dated.Max(d => d.Ms);
        var seen = dated.Where(d => d.Ms == newestMs).Select(d => d.Page.Id!).ToList();

        // Archived pages are skipped everywhere: a page sent to the trash is not a new page.
        var newest = dated.Where(d => !d.Page.Archived).OrderByDescending(d => d.Ms).Take(1)
            .Select(d => ToEvent(d.Page, d.Ms, parameters))
            .ToList();
        return new PollResult(newest, WriteCursor(new NotionCursor(newestMs, seen)));
    }

    private static PollResult NextPoll(List<(NotionPage Page, long Ms)> dated, NotionCursor cursor, NewPageParams parameters)
    {
        // Newer than the cursor, or a late twin of the newest instant that the cursor has not listed.
        // An archived page still moves the cursor on, it just fires nothing.
        var fresh = dated
            .Where(d => d.Ms > cursor.NewestSeenMs || (d.Ms == cursor.NewestSeenMs && !cursor.SeenIds.Contains(d.Page.Id!)))
            .OrderBy(d => d.Ms)
            .ToList();
        if (fresh.Count == 0)
        {
            return new PollResult([], WriteCursor(cursor));
        }

        var newestMs = fresh[^1].Ms;
        var atNewest = fresh.Where(d => d.Ms == newestMs).Select(d => d.Page.Id!);
        var seen = newestMs == cursor.NewestSeenMs ? cursor.SeenIds.Concat(atNewest).Distinct().ToList() : atNewest.ToList();

        // A page that was only edited comes back at the top with a new edit time and is emitted again, but its
        // key is the page id, so the engine drops it: the price of sorting on last_edited_time, which is the
        // only order the database query offers.
        var events = fresh.Where(d => !d.Page.Archived).Select(d => ToEvent(d.Page, d.Ms, parameters)).ToList();
        return new PollResult(events, WriteCursor(new NotionCursor(newestMs, seen)));
    }

    private static TriggerEvent ToEvent(NotionPage page, long ms, NewPageParams parameters) =>
        Event(page.Id!, new NewPageOutput(
            page.Id!,
            page.Url ?? "",
            TitleOf(page),
            page.Parent?.DatabaseId ?? parameters.DatabaseId,
            DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            page.Archived));

    // The title is the property whose type is "title", whatever the database called it.
    private static string TitleOf(NotionPage page) =>
        string.Concat(page.Properties?.Values.OfType<NotionProperty>()
            .FirstOrDefault(p => p.Type == "title")?.Title?.Select(t => t.PlainText) ?? []);

    private static long EditedMs(NotionPage page) =>
        !string.IsNullOrEmpty(page.Id)
        && DateTimeOffset.TryParse(page.LastEditedTime, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var edited)
            ? edited.ToUnixTimeMilliseconds()
            : throw new TransientNodeException("Notion returned a page without an id or a valid last_edited_time.");

    /// <summary>Null on the first poll, and also for a cursor this version cannot read, which then starts over.</summary>
    private static NotionCursor? ReadCursor(JsonElement? cursor)
    {
        if (cursor is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }
        try
        {
            return element.Deserialize<NotionCursor>(NodeJson.Options) is { SeenIds: not null } parsed ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement WriteCursor(NotionCursor cursor) =>
        JsonSerializer.SerializeToElement(cursor, NodeJson.Options);
}
