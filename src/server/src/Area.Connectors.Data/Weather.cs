using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

internal static class Wmo
{
    public static string Describe(int code) => code switch
    {
        0 => "Ciel dégagé",
        1 => "Plutôt dégagé",
        2 => "Partiellement nuageux",
        3 => "Couvert",
        45 or 48 => "Brouillard",
        51 or 53 or 55 => "Bruine",
        56 or 57 => "Bruine verglaçante",
        61 => "Pluie faible",
        63 => "Pluie modérée",
        65 => "Pluie forte",
        66 or 67 => "Pluie verglaçante",
        71 or 73 or 75 => "Chute de neige",
        77 => "Grains de neige",
        80 or 81 or 82 => "Averses de pluie",
        85 or 86 => "Averses de neige",
        95 => "Orage",
        96 or 99 => "Orage avec grêle",
        _ => "Conditions inconnues",
    };
}

public sealed record WeatherPlaceParams(
    [property: Description("Ville à géocoder, par exemple Paris (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Paris")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record TemperatureParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(-90, 70, ErrorMessage = ValidationMessages.Range), Description("Seuil de température en °C")] double Threshold,
    [property: Description("Ville à géocoder, par exemple Paris (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Paris")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record TemperatureOutput(
    [property: Description("Lieu observé")] string Location,
    [property: Description("Température actuelle en °C")] double Temperature,
    [property: Description("Seuil configuré en °C")] double Threshold);

public abstract class TemperatureTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock)
    : Trigger<TemperatureParams, TemperatureOutput>
{
    protected abstract bool Above { get; }
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(15);

    protected override async Task<PollResult> PollAsync(TemperatureParams p, TriggerContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var json = await Api.GetAsync(http,
            $"https://api.open-meteo.com/v1/forecast?latitude={Api.N(place.Latitude)}&longitude={Api.N(place.Longitude)}&current=temperature_2m&timezone=auto",
            "Open-Meteo", ct);
        var t = json.GetProperty("current").Num("temperature_2m");
        var met = Above ? t >= p.Threshold : t <= p.Threshold;
        return Edge.Evaluate(ctx, clock, met, Above ? "above" : "below", null, new TemperatureOutput(place.Name, t, p.Threshold));
    }
}

public sealed class TemperatureAboveTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : TemperatureTrigger(http, geo, clock)
{
    public override string Type => "weather.temperature_above";
    public override string Description => "Se déclenche quand la température atteint ou dépasse le seuil.";
    protected override bool Above => true;
}

public sealed class TemperatureBelowTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : TemperatureTrigger(http, geo, clock)
{
    public override string Type => "weather.temperature_below";
    public override string Description => "Se déclenche quand la température descend au niveau du seuil ou en dessous.";
    protected override bool Above => false;
}

public sealed record RainParams(
    [property: Range(1, 100, ErrorMessage = ValidationMessages.Range), DefaultValue(60), Description("Probabilité de précipitations minimale, en %")] int Probability = 60,
    [property: Description("Ville à géocoder, par exemple Paris (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Paris")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record RainOutput(
    [property: Description("Lieu observé")] string Location,
    [property: Description("Date de demain, AAAA-MM-JJ")] string Date,
    [property: Description("Probabilité de précipitations de demain, en %")] double Probability);

public sealed class RainTomorrowTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : Trigger<RainParams, RainOutput>
{
    public override string Type => "weather.rain_tomorrow";
    public override string Description => "Se déclenche quand la probabilité de pluie de demain atteint le seuil.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(15);

    protected override async Task<PollResult> PollAsync(RainParams p, TriggerContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var json = await Api.GetAsync(http,
            $"https://api.open-meteo.com/v1/forecast?latitude={Api.N(place.Latitude)}&longitude={Api.N(place.Longitude)}&daily=precipitation_probability_max&forecast_days=2&timezone=auto",
            "Open-Meteo", ct);
        var daily = json.GetProperty("daily");
        var probs = daily.GetProperty("precipitation_probability_max");
        var days = daily.GetProperty("time");
        if (probs.GetArrayLength() < 2 || probs[1].ValueKind != JsonValueKind.Number)
        {
            throw new TransientNodeException("Open-Meteo returned no forecast for tomorrow.");
        }
        var date = days[1].GetString() ?? "";
        var prob = probs[1].GetDouble();
        return Edge.Evaluate(ctx, clock, prob >= p.Probability, "rain", date, new RainOutput(place.Name, date, prob));
    }
}

public sealed record CurrentWeatherOutput(
    [property: Description("Lieu")] string Location,
    [property: Description("Température en °C")] double Temperature,
    [property: Description("Vitesse du vent en km/h")] double WindSpeed,
    [property: Description("Humidité relative en %")] double Humidity,
    [property: Description("Code météo WMO")] int WeatherCode,
    [property: Description("Description en français")] string Description);

public sealed class GetCurrentWeatherReaction(IHttpClientFactory http, GeoLocator geo) : Reaction<WeatherPlaceParams, CurrentWeatherOutput>
{
    public override string Type => "weather.get_current";
    public override string Description => "Récupère la météo actuelle d'un lieu.";

    protected override async Task<CurrentWeatherOutput> ExecuteAsync(WeatherPlaceParams p, ReactionContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var json = await Api.GetAsync(http,
            $"https://api.open-meteo.com/v1/forecast?latitude={Api.N(place.Latitude)}&longitude={Api.N(place.Longitude)}&current=temperature_2m,relative_humidity_2m,wind_speed_10m,weather_code&timezone=auto",
            "Open-Meteo", ct);
        var c = json.GetProperty("current");
        var code = (int)c.Num("weather_code");
        return new CurrentWeatherOutput(place.Name, c.Num("temperature_2m"), c.Num("wind_speed_10m"), c.Num("relative_humidity_2m"), code, Wmo.Describe(code));
    }
}
