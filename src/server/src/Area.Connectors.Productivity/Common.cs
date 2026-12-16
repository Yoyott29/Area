using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

/// <summary>Base of every polling node of this project: gives the shared HttpClient.</summary>
public abstract class ProdTrigger<TParams, TOutput>(IHttpClientFactory factory) : Trigger<TParams, TOutput>
    where TParams : class
    where TOutput : class
{
    protected HttpClient Http => factory.CreateClient(ProductivityConnectors.HttpClientName);

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(2);

    protected static TriggerEvent Ev(string key, TOutput output) => Event(key, output);

    /// <summary>
    /// "New item" logic. The cursor holds the keys already seen. First poll: silent (what exists predates the
    /// workflow). A manual run returns the items newest first so the latest one can be tried at once.
    /// </summary>
    protected static PollResult NewItems(TriggerContext ctx, IEnumerable<TriggerEvent> newestFirst)
    {
        var items = newestFirst.Take(10).ToList();
        HashSet<string>? seen = ctx.Cursor is { ValueKind: JsonValueKind.Array } a
            ? a.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToHashSet()
            : null;
        IReadOnlyList<TriggerEvent> events = ctx.Manual ? items
            : seen is null ? []
            : items.Where(e => !seen.Contains(e.Key)).Reverse().ToList();
        var next = items.Select(e => e.Key).Concat(seen ?? []).Distinct().Take(100).ToList();
        return new PollResult(events, JsonSerializer.SerializeToElement(next));
    }
}

public abstract class ProdReaction<TParams, TOutput>(IHttpClientFactory factory) : Reaction<TParams, TOutput>
    where TParams : class
    where TOutput : class
{
    protected HttpClient Http => factory.CreateClient(ProductivityConnectors.HttpClientName);
}

/// <summary>Small helpers shared by the services.</summary>
internal static class Prod
{
    public static IEnumerable<JsonElement> Items(JsonElement array) =>
        array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

    public static JsonElement Prop(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    public static async Task<string> GoogleTokenAsync(IConnectionAccessor connection, CancellationToken ct) =>
        await connection.GetAccessTokenAsync(ct);

    public static string Q(string value) => Uri.EscapeDataString(value);

    public static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static string Slug(string host)
    {
        var h = host.Trim().Replace("https://", "").Replace("http://", "").TrimEnd('/');
        return h.Contains('.') ? h : h + ".atlassian.net";
    }

    /// <summary>Comma separated values, or a JSON array, as a list of strings.</summary>
    public static List<object?> Values(string text)
    {
        var t = text.Trim();
        if (t.StartsWith('['))
        {
            try
            {
                return JsonSerializer.Deserialize<List<JsonElement>>(t)!
                    .Select(e => e.ValueKind switch
                    {
                        JsonValueKind.String => (object?)e.GetString(),
                        JsonValueKind.Number => e.GetDouble(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.Null => null,
                        _ => e.GetRawText(),
                    }).ToList();
            }
            catch (JsonException)
            {
                // Not valid JSON: treat as comma separated text below.
            }
        }
        return t.Split(',', StringSplitOptions.TrimEntries).Cast<object?>().ToList();
    }

    private static readonly Regex Relative = new(@"^\s*(?:in|dans)\s+(\d+)\s*(m|min|mins|minute|minutes|h|hour|hours|heure|heures|d|day|days|jour|jours)\s*$", RegexOptions.IgnoreCase);

    /// <summary>ISO 8601 date-time, "now", or "in X minutes/hours/days".</summary>
    public static DateTimeOffset ParseWhen(string text, DateTimeOffset now, string field)
    {
        var t = text.Trim();
        if (t.Equals("now", StringComparison.OrdinalIgnoreCase) || t.Equals("maintenant", StringComparison.OrdinalIgnoreCase))
        {
            return now;
        }
        if (Relative.Match(t) is { Success: true } m)
        {
            var n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var unit = char.ToLowerInvariant(m.Groups[2].Value[0]);
            return unit switch { 'h' => now.AddHours(n), 'd' or 'j' => now.AddDays(n), _ => now.AddMinutes(n) };
        }
        if (DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed;
        }
        throw new PermanentNodeException("invalid_params", $"{field}: expected an ISO 8601 date-time or 'in X minutes'.");
    }

    public static string Basic(string user, string secret) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{secret}"));
}
