using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text.Json;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class JokesService
{
    public static IServiceCollection AddJokesService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("jokes", "Blagues", AuthKind.None)
        {
            Category = ServiceCategories.Media,
            Color = "#F97316",
            Icon = null,
            Description = "Blagues en français ou en anglais, à la demande ou une fois par jour.",
        });
        services.AddNode<GetJokeReaction>();
        return services.AddNode<JokeOfTheDayTrigger>();
    }

    public static async Task<string> FetchAsync(HttpClient http, string language, CancellationToken ct)
    {
        if (language == "en")
        {
            var json = await ConnectorHttp.GetJsonAsync(http, "https://icanhazdadjoke.com/", ct,
                r => r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json")), "icanhazdadjoke");
            return json.Str("joke");
        }
        var fr = await ConnectorHttp.GetJsonAsync(http, "https://v2.jokeapi.dev/joke/Any?lang=fr&safe-mode", ct, service: "JokeAPI");
        if (fr.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.True)
        {
            throw new TransientNodeException("JokeAPI found no joke.");
        }
        var single = fr.Str("joke");
        return single != "" ? single : $"{fr.Str("setup")}\n{fr.Str("delivery")}";
    }
}

public sealed record GetJokeParams(
    [property: AllowedValues("fr", "en"), Description("Langue de la blague"), DefaultValue("fr")] string? Language = "fr");

public sealed record JokeOutput(
    [property: Description("Texte de la blague")] string Joke);

public sealed class GetJokeReaction(IHttpClientFactory httpClients) : Reaction<GetJokeParams, JokeOutput>
{
    public override string Type => "jokes.get_joke";

    public override string Description => "Récupère une blague au hasard.";

    protected override async Task<JokeOutput> ExecuteAsync(GetJokeParams p, ReactionContext ctx, CancellationToken ct) =>
        new(await JokesService.FetchAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), p.Language ?? "fr", ct));
}

public sealed class JokeOfTheDayTrigger(IHttpClientFactory httpClients, TimeProvider clock) : Trigger<GetJokeParams, JokeOutput>
{
    public override string Type => "jokes.joke_of_the_day";

    public override string Description => "Se déclenche une fois par jour avec une nouvelle blague.";

    protected override async Task<PollResult> PollAsync(GetJokeParams p, TriggerContext ctx, CancellationToken ct)
    {
        var today = Helpers.Today(clock);
        var done = ctx.Cursor is { ValueKind: JsonValueKind.Object } c && c.Str("date") == today;
        if (done && !ctx.Manual)
        {
            return new PollResult([], ctx.Cursor);
        }
        var joke = await JokesService.FetchAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), p.Language ?? "fr", ct);
        var key = ctx.Manual ? "manual:" + clock.GetUtcNow().UtcTicks : "joke:" + today;
        return new PollResult([Event(key, new JokeOutput(joke))], done ? ctx.Cursor : Helpers.Cursor(new { date = today }));
    }
}
