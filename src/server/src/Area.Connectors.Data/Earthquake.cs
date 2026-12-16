using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record EarthquakeParams(
    [property: Range(0, 10, ErrorMessage = ValidationMessages.Range), DefaultValue(4.5), Description("Magnitude minimale")] double MinMagnitude = 4.5,
    [property: StringLength(100, ErrorMessage = ValidationMessages.MaxLength), Description("Texte à trouver dans le lieu (optionnel), par exemple Japan ou California"), Display(Prompt = "Japan")] string? Region = null);

public sealed record EarthquakeOutput(
    [property: Description("Magnitude")] double Magnitude,
    [property: Description("Lieu")] string Place,
    [property: Description("Date du séisme (ISO 8601, UTC)")] string Time,
    [property: Description("Profondeur en km")] double DepthKm,
    [property: Description("Latitude")] double Latitude,
    [property: Description("Longitude")] double Longitude,
    [property: Description("Page de l'événement sur USGS")] string Url);

public sealed class NewEarthquakeTrigger(IHttpClientFactory http) : Trigger<EarthquakeParams, EarthquakeOutput>
{
    public override string Type => "earthquake.new_earthquake";
    public override string Description => "Se déclenche à chaque nouveau séisme (source USGS) au-dessus d'une magnitude, dans une région optionnelle.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(EarthquakeParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await Api.GetAsync(http, "https://earthquake.usgs.gov/earthquakes/feed/v1.0/summary/all_day.geojson", "USGS", ct);
        var events = new List<(long Time, TriggerEvent Event)>();
        foreach (var f in json.GetProperty("features").EnumerateArray())
        {
            var props = f.GetProperty("properties");
            if (Api.Opt(props, "mag") is not { } mag || mag < p.MinMagnitude)
            {
                continue;
            }
            var place = props.Str("place");
            if (!string.IsNullOrWhiteSpace(p.Region) && !place.Contains(p.Region.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var time = (long)props.Num("time");
            var coords = f.GetProperty("geometry").GetProperty("coordinates");
            var output = new EarthquakeOutput(mag, place, Api.Iso(DateTimeOffset.FromUnixTimeMilliseconds(time)),
                coords.GetArrayLength() > 2 ? coords[2].GetDouble() : 0, coords[1].GetDouble(), coords[0].GetDouble(), props.Str("url"));
            events.Add((time, new TriggerEvent("quake:" + f.Str("id"), output)));
        }
        var newest = events.OrderByDescending(e => e.Time).Take(10).Select(e => e.Event).ToList();
        return new PollResult(newest, null);
    }
}
