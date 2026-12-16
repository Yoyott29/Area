using System.ComponentModel;
using Area.Abstractions;
using Microsoft.Extensions.Configuration;

namespace Area.Connectors.Data;

public sealed record NoParams();

public sealed record ApodOutput(
    [property: Description("Titre")] string Title,
    [property: Description("Explication de l'image (en anglais)")] string Explanation,
    [property: Description("Date, AAAA-MM-JJ")] string Date,
    [property: Description("Adresse de l'image ou de la vidéo")] string Url,
    [property: Description("Adresse de l'image en haute définition (peut être vide)")] string HdUrl,
    [property: Description("Type de média : image ou video")] string MediaType,
    [property: Description("Auteur de l'image (peut être vide)")] string Copyright);

internal static class Apod
{
    public static async Task<ApodOutput> FetchAsync(IHttpClientFactory http, IConfiguration config, CancellationToken ct)
    {
        var key = config["NASA_API_KEY"];
        if (string.IsNullOrWhiteSpace(key))
        {
            key = "DEMO_KEY";
        }
        var j = await Api.GetAsync(http, $"https://api.nasa.gov/planetary/apod?api_key={Api.Q(key)}", "NASA", ct);
        return new ApodOutput(j.Str("title"), j.Str("explanation"), j.Str("date"), j.Str("url"), j.Str("hdurl"), j.Str("media_type"), j.Str("copyright").Trim());
    }
}

public sealed class NewPictureOfTheDayTrigger(IHttpClientFactory http, IConfiguration config) : Trigger<NoParams, ApodOutput>
{
    public override string Type => "nasa.new_picture_of_the_day";
    public override string Description => "Se déclenche quand la NASA publie une nouvelle image astronomique du jour.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromHours(1);

    protected override async Task<PollResult> PollAsync(NoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var apod = await Apod.FetchAsync(http, config, ct);
        return new PollResult([Event("apod:" + apod.Date, apod)], null);
    }
}

public sealed class GetPictureOfTheDayReaction(IHttpClientFactory http, IConfiguration config) : Reaction<NoParams, ApodOutput>
{
    public override string Type => "nasa.get_picture_of_the_day";
    public override string Description => "Récupère l'image astronomique du jour de la NASA.";

    protected override Task<ApodOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct) =>
        Apod.FetchAsync(http, config, ct);
}
