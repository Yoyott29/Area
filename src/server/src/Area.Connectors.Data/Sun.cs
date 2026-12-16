using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record SunParams(
    [property: Range(-720, 720, ErrorMessage = ValidationMessages.Range), DefaultValue(0), Description("Décalage en minutes par rapport à l'événement (négatif : avant, positif : après)")] int OffsetMinutes = 0,
    [property: Description("Ville à géocoder, par exemple Paris (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Paris")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record SunOutput(
    [property: Description("Lieu")] string Location,
    [property: Description("Événement : sunrise ou sunset")] string Event,
    [property: Description("Heure de l'événement (ISO 8601, UTC)")] string EventTime,
    [property: Description("Heure de lever du soleil du jour (ISO 8601, UTC)")] string Sunrise,
    [property: Description("Heure de coucher du soleil du jour (ISO 8601, UTC)")] string Sunset);

public abstract class SunTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : Trigger<SunParams, SunOutput>
{
    protected abstract string Field { get; }
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(5);

    protected override async Task<PollResult> PollAsync(SunParams p, TriggerContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var now = clock.GetUtcNow();
        var date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var j = await Api.GetAsync(http,
            $"https://api.sunrise-sunset.org/json?lat={Api.N(place.Latitude)}&lng={Api.N(place.Longitude)}&formatted=0&date={date}", "sunrise-sunset.org", ct);
        if (j.Str("status") != "OK" || !j.TryGetProperty("results", out var r))
        {
            throw new TransientNodeException("sunrise-sunset.org returned no result.");
        }
        var sunrise = r.Str("sunrise");
        var sunset = r.Str("sunset");
        var eventTime = DateTimeOffset.Parse(r.Str(Field), CultureInfo.InvariantCulture).AddMinutes(p.OffsetMinutes);
        var output = new SunOutput(place.Name, Field, Api.Iso(eventTime), sunrise, sunset);
        if (ctx.Manual)
        {
            return new PollResult([Event("manual:" + now.ToUnixTimeSeconds(), output)], null);
        }
        // Once per day: the key is the date, and the event only counts during the 24 h after the moment.
        var due = now >= eventTime && now - eventTime < TimeSpan.FromHours(24);
        return new PollResult(due ? [Event($"{Field}:{date}", output)] : [], null);
    }
}

public sealed class SunriseTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : SunTrigger(http, geo, clock)
{
    public override string Type => "sun.sunrise";
    public override string Description => "Se déclenche chaque jour au lever du soleil, avec un décalage optionnel.";
    protected override string Field => "sunrise";
}

public sealed class SunsetTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : SunTrigger(http, geo, clock)
{
    public override string Type => "sun.sunset";
    public override string Description => "Se déclenche chaque jour au coucher du soleil, avec un décalage optionnel.";
    protected override string Field => "sunset";
}
