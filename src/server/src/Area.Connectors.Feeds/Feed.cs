using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Area.Abstractions;

namespace Area.Connectors.Feeds;

/// <summary>Helpers shared by the nodes of this project: HTTP client, text cleaning, JSON reading, feed parsing.</summary>
internal static partial class Feed
{
    public const int MaxItems = 10;
    public const int MaxText = 1000;
    public const string UrlPattern = @"^https?://\S+$";
    public const string UrlMessage = "Le champ {0} doit être une adresse commençant par http:// ou https://.";

    public static HttpClient Client(IHttpClientFactory factory) => factory.CreateClient(FeedsConnectors.HttpClientName);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();

    /// <summary>Strips HTML tags, decodes entities, collapses whitespace and caps the length.</summary>
    public static string Clean(string? html, int max = MaxText)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }
        var text = WebUtility.HtmlDecode(TagRegex().Replace(html.Replace("<br", " <br").Replace("</p>", " </p>"), ""));
        return Cap(SpaceRegex().Replace(text, " ").Trim(), max);
    }

    public static string Cap(string? text, int max = MaxText) =>
        text is null ? "" : text.Length <= max ? text : text[..(max - 1)] + "…";

    /// <summary>Normalizes a date text (ISO 8601, RFC 822...) to ISO 8601 UTC; returns the input when unreadable.</summary>
    public static string Date(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
            : text ?? "";

    public static string Unix(double seconds) =>
        seconds <= 0 ? "" : DateTimeOffset.FromUnixTimeSeconds((long)seconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Refuses addresses that are not public http(s) hosts (no loopback, private or single-label hosts).</summary>
    public static Uri PublicUri(string url, string field, bool httpsOnly = false)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps && (httpsOnly || uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new PermanentNodeException("invalid_url", $"The {field} value is not a valid {(httpsOnly ? "https" : "http(s)")} address.");
        }
        var host = uri.Host;
        var blocked = host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || !host.Contains('.') && !host.Contains(':')
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase);
        if (IPAddress.TryParse(host.Trim('[', ']'), out var ip))
        {
            var b = ip.GetAddressBytes();
            blocked |= IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal
                || b.Length == 4 && (b[0] is 10 or 0 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168);
        }
        return blocked ? throw new PermanentNodeException("invalid_url", $"The {field} address must be a public host.") : uri;
    }

    public static bool Contains(string? keyword, params string?[] fields) =>
        string.IsNullOrWhiteSpace(keyword)
        || fields.Any(f => f is not null && f.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<JsonElement> Arr(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray() : [];

    public static JsonElement Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    /// <summary>A list of strings stored either as a JSON array or as a comma-separated text.</summary>
    public static List<string> Strings(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return [];
        }
        return v.ValueKind switch
        {
            JsonValueKind.Array => v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList(),
            JsonValueKind.String => (v.GetString() ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList(),
            _ => [],
        };
    }

    public static PollResult Result(IEnumerable<TriggerEvent> events) => new(events.Take(MaxItems).ToList(), null);

    // ---- RSS 2.0 / Atom parsing ----

    public static List<FeedEntry> Parse(string xml, int max = MaxItems)
    {
        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml.TrimStart('﻿', ' ', '\n', '\r', '\t')),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            doc = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            throw new PermanentNodeException("invalid_feed", "The address does not return a valid RSS or Atom feed.");
        }

        var entries = doc.Descendants().Where(e => e.Name.LocalName is "item" or "entry").Take(max).Select(ToEntry).ToList();
        if (entries.Count == 0 && doc.Root?.Name.LocalName is not ("rss" or "feed" or "RDF"))
        {
            throw new PermanentNodeException("invalid_feed", "The address does not return a valid RSS or Atom feed.");
        }
        return entries;
    }

    private static string Child(XElement e, params string[] names) =>
        names.Select(n => e.Elements().FirstOrDefault(c => c.Name.LocalName == n)?.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    private static FeedEntry ToEntry(XElement item)
    {
        string link = "";
        var links = item.Elements().Where(c => c.Name.LocalName == "link").ToList();
        var chosen = links.FirstOrDefault(l => (string?)l.Attribute("rel") is null or "alternate") ?? links.FirstOrDefault();
        if (chosen is not null)
        {
            link = ((string?)chosen.Attribute("href") ?? chosen.Value).Trim();
        }

        var authors = item.Elements().Where(c => c.Name.LocalName is "author" or "creator")
            .Select(a => a.Elements().FirstOrDefault(c => c.Name.LocalName == "name")?.Value ?? a.Value)
            .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => Clean(a, 200)).ToList();

        var summary = Child(item, "summary", "description", "content", "encoded");
        if (summary == "")
        {
            summary = item.Descendants().FirstOrDefault(c => c.Name.LocalName == "description")?.Value ?? "";
        }

        var thumb = item.Descendants().Where(c => c.Name.LocalName is "thumbnail" or "enclosure" or "content")
            .Select(c => (string?)c.Attribute("url")).FirstOrDefault(u => !string.IsNullOrEmpty(u)) ?? "";

        var title = Clean(Child(item, "title"), 500);
        var id = Child(item, "id", "guid");
        return new FeedEntry(
            id != "" ? id : link != "" ? link : title,
            title, link, string.Join(", ", authors),
            Date(Child(item, "published", "pubDate", "date", "updated")),
            Clean(summary), thumb, Child(item, "videoId"));
    }
}

internal sealed record FeedEntry(string Id, string Title, string Url, string Author, string PublishedAt, string Summary, string ThumbnailUrl, string ExternalId);

/// <summary>Output shared by the generic "new item" triggers.</summary>
public sealed record FeedItemOutput(
    [property: System.ComponentModel.Description("Identifiant unique de l'élément")] string Id,
    [property: System.ComponentModel.Description("Titre de l'élément")] string Title,
    [property: System.ComponentModel.Description("Adresse web de l'élément")] string Url,
    [property: System.ComponentModel.Description("Auteur de l'élément")] string Author,
    [property: System.ComponentModel.Description("Date de publication (ISO 8601)")] string PublishedAt,
    [property: System.ComponentModel.Description("Résumé de l'élément, sans balises HTML")] string Summary);
