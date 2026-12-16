using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

internal static class Api
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string N(double d) => d.ToString("0.#####", Inv);

    public static string Q(string s) => Uri.EscapeDataString(s.Trim());

    public static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);

    public static Task<JsonElement> GetAsync(IHttpClientFactory f, string url, string service, CancellationToken ct) =>
        ConnectorHttp.GetJsonAsync(f.CreateClient(DataConnectors.HttpClientName), url, ct, null, service);

    public static double? Opt(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : null;

    /// <summary>Great-circle distance in km.</summary>
    public static double Distance(double lat1, double lon1, double lat2, double lon2)
    {
        double R(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(R(lat2 - lat1) / 2), 2)
            + Math.Cos(R(lat1)) * Math.Cos(R(lat2)) * Math.Pow(Math.Sin(R(lon2 - lon1) / 2), 2);
        return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}

public sealed record Place(double Latitude, double Longitude, string Name);

/// <summary>Turns a city name (Open-Meteo geocoding, cached in memory) or explicit coordinates into a place.</summary>
public sealed class GeoLocator(IHttpClientFactory http)
{
    readonly ConcurrentDictionary<string, Place> cache = new();

    public async Task<Place> ResolveAsync(string? city, double? lat, double? lon, CancellationToken ct)
    {
        if (lat is { } la && lon is { } lo)
        {
            return new Place(la, lo, $"{Api.N(la)}, {Api.N(lo)}");
        }
        if (string.IsNullOrWhiteSpace(city))
        {
            throw new PermanentNodeException(ValidationCodes.InvalidParams, "Give a city, or both latitude and longitude.");
        }
        var key = city.Trim().ToLowerInvariant();
        if (cache.TryGetValue(key, out var hit))
        {
            return hit;
        }
        var json = await Api.GetAsync(http,
            $"https://geocoding-api.open-meteo.com/v1/search?name={Api.Q(city)}&count=1&language=fr", "Open-Meteo geocoding", ct);
        if (!json.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
        {
            throw new PermanentNodeException("not_found", $"No place found for \"{city.Trim()}\".");
        }
        var r = results[0];
        var place = new Place(r.Num("latitude"), r.Num("longitude"), $"{r.Str("name")}, {r.Str("country")}".TrimEnd(',', ' '));
        cache[key] = place;
        return place;
    }
}

/// <summary>Edge detection for threshold triggers: fire once when the condition turns true.</summary>
internal static class Edge
{
    public static PollResult Evaluate(TriggerContext ctx, TimeProvider clock, bool met, string prefix, string? scope, object output)
    {
        var now = clock.GetUtcNow();
        var cursor = JsonSerializer.SerializeToElement(new { active = met, scope });
        if (ctx.Manual)
        {
            return new PollResult([new TriggerEvent("manual:" + now.ToUnixTimeSeconds(), output)], cursor);
        }
        bool? previous = null;
        if (ctx.Cursor is { ValueKind: JsonValueKind.Object } c
            && c.TryGetProperty("active", out var a) && a.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            var oldScope = c.TryGetProperty("scope", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            if (oldScope == scope)
            {
                previous = a.GetBoolean();
            }
        }
        IReadOnlyList<TriggerEvent> events = met && previous != true
            ? [new TriggerEvent($"{prefix}:{scope ?? now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}", output)]
            : [];
        return new PollResult(events, cursor);
    }
}
