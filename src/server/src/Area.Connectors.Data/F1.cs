using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record RaceResultOutput(
    [property: Description("Nom du vainqueur")] string Winner,
    [property: Description("Nom du Grand Prix")] string RaceName,
    [property: Description("Circuit")] string Circuit,
    [property: Description("Date de la course, AAAA-MM-JJ")] string Date,
    [property: Description("Podium en texte, par exemple 1. A, 2. B, 3. C")] string Podium,
    [property: Description("Saison")] string Season,
    [property: Description("Manche")] string Round);

public sealed record NextRaceOutput(
    [property: Description("Vrai si une course est programmée")] bool Found,
    [property: Description("Nom du Grand Prix")] string RaceName,
    [property: Description("Circuit")] string Circuit,
    [property: Description("Ville")] string Locality,
    [property: Description("Pays")] string Country,
    [property: Description("Date de la course, AAAA-MM-JJ")] string Date,
    [property: Description("Heure de départ (UTC), si connue")] string Time,
    [property: Description("Nombre de jours avant la course")] int DaysUntil);

public sealed class NewRaceResultTrigger(IHttpClientFactory http) : Trigger<NoParams, RaceResultOutput>
{
    public override string Type => "f1.new_race_result";
    public override string Description => "Se déclenche quand les résultats d'un nouveau Grand Prix de Formule 1 sont publiés.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromHours(1);

    protected override async Task<PollResult> PollAsync(NoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await Api.GetAsync(http, "https://api.jolpi.ca/ergast/f1/current/last/results.json", "Jolpica F1", ct);
        var races = json.GetProperty("MRData").GetProperty("RaceTable").GetProperty("Races");
        if (races.GetArrayLength() == 0)
        {
            return new PollResult([], null);
        }
        var race = races[0];
        var results = race.GetProperty("Results").EnumerateArray().OrderBy(r => r.Num("position")).Take(3).ToList();
        string Name(JsonElement r) => $"{r.GetProperty("Driver").Str("givenName")} {r.GetProperty("Driver").Str("familyName")}";
        var output = new RaceResultOutput(results.Count > 0 ? Name(results[0]) : "", race.Str("raceName"),
            race.GetProperty("Circuit").Str("circuitName"), race.Str("date"),
            string.Join(", ", results.Select((r, i) => $"{i + 1}. {Name(r)}")), race.Str("season"), race.Str("round"));
        return new PollResult([Event($"f1:{output.Season}:{output.Round}", output)], null);
    }
}

public sealed class NextRaceReaction(IHttpClientFactory http, TimeProvider clock) : Reaction<NoParams, NextRaceOutput>
{
    public override string Type => "f1.next_race";
    public override string Description => "Récupère le prochain Grand Prix de Formule 1 (found vaut faux entre deux saisons).";

    protected override async Task<NextRaceOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct)
    {
        var json = await Api.GetAsync(http, "https://api.jolpi.ca/ergast/f1/current.json", "Jolpica F1", ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        foreach (var race in json.GetProperty("MRData").GetProperty("RaceTable").GetProperty("Races").EnumerateArray())
        {
            if (!DateOnly.TryParse(race.Str("date"), CultureInfo.InvariantCulture, out var date) || date < today)
            {
                continue;
            }
            var circuit = race.GetProperty("Circuit");
            var loc = circuit.GetProperty("Location");
            return new NextRaceOutput(true, race.Str("raceName"), circuit.Str("circuitName"), loc.Str("locality"), loc.Str("country"),
                race.Str("date"), race.Str("time"), date.DayNumber - today.DayNumber);
        }
        return new NextRaceOutput(false, "", "", "", "", "", "", 0);
    }
}
