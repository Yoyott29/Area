using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record IssOverheadParams(
    [property: Range(100, 5000, ErrorMessage = ValidationMessages.Range), DefaultValue(800), Description("Rayon autour du lieu, en km (la position est relevée toutes les minutes : évitez un rayon trop petit)")] int RadiusKm = 800,
    [property: Description("Ville à géocoder, par exemple Paris (ignorée si latitude et longitude sont renseignées)"), Display(Prompt = "Paris")] string? City = null,
    [property: Range(-90, 90, ErrorMessage = ValidationMessages.Range), Description("Latitude en degrés (avec la longitude, remplace la ville)")] double? Latitude = null,
    [property: Range(-180, 180, ErrorMessage = ValidationMessages.Range), Description("Longitude en degrés")] double? Longitude = null);

public sealed record IssOverheadOutput(
    [property: Description("Lieu observé")] string Location,
    [property: Description("Distance entre l'ISS et le lieu, en km")] double DistanceKm,
    [property: Description("Latitude de l'ISS")] double Latitude,
    [property: Description("Longitude de l'ISS")] double Longitude,
    [property: Description("Altitude de l'ISS en km")] double AltitudeKm);

public sealed record IssPositionOutput(
    [property: Description("Latitude de l'ISS")] double Latitude,
    [property: Description("Longitude de l'ISS")] double Longitude,
    [property: Description("Altitude en km")] double AltitudeKm,
    [property: Description("Vitesse en km/h")] double VelocityKmh,
    [property: Description("Visibilité : daylight, visible ou eclipsed")] string Visibility,
    [property: Description("Date de la mesure (ISO 8601, UTC)")] string Time);

internal static class Iss
{
    public static Task<System.Text.Json.JsonElement> PositionAsync(IHttpClientFactory http, CancellationToken ct) =>
        Api.GetAsync(http, "https://api.wheretheiss.at/v1/satellites/25544", "wheretheiss.at", ct);
}

public sealed class IssOverheadTrigger(IHttpClientFactory http, GeoLocator geo, TimeProvider clock) : Trigger<IssOverheadParams, IssOverheadOutput>
{
    public override string Type => "iss.iss_overhead";
    public override string Description => "Se déclenche quand l'ISS passe à moins d'un certain rayon d'un lieu.";

    protected override async Task<PollResult> PollAsync(IssOverheadParams p, TriggerContext ctx, CancellationToken ct)
    {
        var place = await geo.ResolveAsync(p.City, p.Latitude, p.Longitude, ct);
        var j = await Iss.PositionAsync(http, ct);
        var d = Api.Distance(place.Latitude, place.Longitude, j.Num("latitude"), j.Num("longitude"));
        return Edge.Evaluate(ctx, clock, d <= p.RadiusKm, "overhead", null,
            new IssOverheadOutput(place.Name, Math.Round(d), j.Num("latitude"), j.Num("longitude"), Math.Round(j.Num("altitude"), 1)));
    }
}

public sealed class GetIssPositionReaction(IHttpClientFactory http) : Reaction<NoParams, IssPositionOutput>
{
    public override string Type => "iss.get_position";
    public override string Description => "Récupère la position actuelle de la Station spatiale internationale.";

    protected override async Task<IssPositionOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var j = await Iss.PositionAsync(http, ct);
        return new IssPositionOutput(j.Num("latitude"), j.Num("longitude"), Math.Round(j.Num("altitude"), 1), Math.Round(j.Num("velocity")),
            j.Str("visibility"), Api.Iso(DateTimeOffset.FromUnixTimeSeconds((long)j.Num("timestamp"))));
    }
}
