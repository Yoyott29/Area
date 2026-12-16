using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Data;

internal static class Eaqi
{
    public static string Level(double v) => v switch
    {
        <= 20 => "Bon",
        <= 40 => "Correct",
        <= 60 => "Moyen",
        <= 80 => "Médiocre",
        <= 100 => "Mauvais",
        _ => "Très mauvais",
    };

    public static Task<System.Text.Json.JsonElement> CurrentAsync(IHttpClientFactory http, Place p, CancellationToken ct) =>
        Api.GetAsync(http,
            $"https://air-quality-api.open-meteo.com/v1/air-quality?latitude={Api.N(p.Latitude)}&longitude={Api.N(p.Longitude)}&current=european_aqi,pm10,pm2_5",
            "Open-Meteo air quality", ct);
}

public sealed record AqiAboveParams(
    [property: Range(1, 500, ErrorMessage = ValidationMessages.Range), DefaultValue(60), Description("Seuil de l'indice européen de qualité de l'air (60 = moyen)")] int Threshold = 60,
    [property: Description("Ville à géocoder, par exemple Lyon (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Lyon")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record AirQualityOutput(
    [property: Description("Lieu")] string Location,
    [property: Description("Indice européen de qualité de l'air")] double Aqi,
    [property: Description("Niveau en français (Bon, Moyen, Mauvais...)")] string Level,
    [property: Description("PM10 en µg/m³")] double Pm10,
    [property: Description("PM2.5 en µg/m³")] double Pm25);

public sealed class AqiAboveTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : Trigger<AqiAboveParams, AirQualityOutput>
{
    public override string Type => "air_quality.aqi_above";
    public override string Description => "Se déclenche quand l'indice de qualité de l'air atteint le seuil.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(30);

    protected override async Task<PollResult> PollAsync(AqiAboveParams p, TriggerContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var c = (await Eaqi.CurrentAsync(http, place, ct)).GetProperty("current");
        var aqi = c.Num("european_aqi");
        return Edge.Evaluate(ctx, clock, aqi >= p.Threshold, "aqi", null,
            new AirQualityOutput(place.Name, aqi, Eaqi.Level(aqi), c.Num("pm10"), c.Num("pm2_5")));
    }
}

public sealed class GetAirQualityReaction(IHttpClientFactory http, GeoLocator geo) : Reaction<WeatherPlaceParams, AirQualityOutput>
{
    public override string Type => "air_quality.get_current";
    public override string Description => "Récupère la qualité de l'air actuelle d'un lieu.";

    protected override async Task<AirQualityOutput> ExecuteAsync(WeatherPlaceParams p, ReactionContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var c = (await Eaqi.CurrentAsync(http, place, ct)).GetProperty("current");
        var aqi = c.Num("european_aqi");
        return new AirQualityOutput(place.Name, aqi, Eaqi.Level(aqi), c.Num("pm10"), c.Num("pm2_5"));
    }
}
