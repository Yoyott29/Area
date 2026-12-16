using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record CountryParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(80, MinimumLength = 2, ErrorMessage = ValidationMessages.Length), Description("Nom du pays (anglais ou français courant) ou code ISO à 2 ou 3 lettres, par exemple France ou JP"), Display(Prompt = "France")] string Name);

public sealed record CountryOutput(
    [property: Description("Nom du pays")] string Name,
    [property: Description("Capitale")] string Capital,
    [property: Description("Population")] long Population,
    [property: Description("Région du monde")] string Region,
    [property: Description("Drapeau en émoji")] string Flag,
    [property: Description("Adresse de l'image du drapeau")] string FlagUrl,
    [property: Description("Code ISO à 2 lettres")] string Iso2,
    [property: Description("Code ISO à 3 lettres")] string Iso3,
    [property: Description("Niveau de revenu (classification Banque mondiale)")] string IncomeLevel);

public sealed class GetCountryReaction(IHttpClientFactory http) : Reaction<CountryParams, CountryOutput>
{
    // World Bank country list (aggregates removed), loaded once.
    static readonly SemaphoreSlim Gate = new(1, 1);
    static List<JsonElement>? countries;

    static readonly Dictionary<string, string> French = new()
    {
        ["allemagne"] = "germany", ["espagne"] = "spain", ["italie"] = "italy", ["royaume-uni"] = "united kingdom",
        ["etats-unis"] = "united states", ["belgique"] = "belgium", ["suisse"] = "switzerland", ["japon"] = "japan",
        ["chine"] = "china", ["inde"] = "india", ["bresil"] = "brazil", ["pays-bas"] = "netherlands",
        ["autriche"] = "austria", ["irlande"] = "ireland", ["pologne"] = "poland", ["grece"] = "greece",
        ["russie"] = "russian federation", ["mexique"] = "mexico", ["maroc"] = "morocco", ["algerie"] = "algeria",
        ["tunisie"] = "tunisia", ["senegal"] = "senegal", ["turquie"] = "turkiye", ["coree du sud"] = "korea, rep.",
    };

    public override string Type => "country.get_country";
    public override string Description => "Récupère la capitale, la population, la région et le drapeau d'un pays.";

    static string Norm(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Trim().ToLowerInvariant();

    async Task<List<JsonElement>> LoadAsync(CancellationToken ct)
    {
        if (countries is not null)
        {
            return countries;
        }
        await Gate.WaitAsync(ct);
        try
        {
            if (countries is null)
            {
                var json = await Api.GetAsync(http, "https://api.worldbank.org/v2/country?format=json&per_page=400", "World Bank", ct);
                countries = json.ValueKind == JsonValueKind.Array && json.GetArrayLength() > 1
                    ? json[1].EnumerateArray().Where(c => c.GetProperty("region").Str("value") != "Aggregates").ToList()
                    : throw new TransientNodeException("World Bank returned no country list.");
            }
            return countries;
        }
        finally
        {
            Gate.Release();
        }
    }

    static string Emoji(string iso2) =>
        iso2.Length == 2 ? string.Concat(iso2.ToUpperInvariant().Select(c => char.ConvertFromUtf32(0x1F1E6 + c - 'A'))) : "";

    protected override async Task<CountryOutput> ExecuteAsync(CountryParams p, ReactionContext ctx, CancellationToken ct)
    {
        var all = await LoadAsync(ct);
        var wanted = Norm(p.Name);
        if (French.TryGetValue(wanted, out var english))
        {
            wanted = english;
        }
        JsonElement? found = all.Cast<JsonElement?>().FirstOrDefault(x => Norm(x!.Value.Str("name")) == wanted || Norm(x.Value.Str("iso2Code")) == wanted || Norm(x.Value.Str("id")) == wanted)
            ?? all.Cast<JsonElement?>().FirstOrDefault(x => Norm(x!.Value.Str("name")).StartsWith(wanted, StringComparison.Ordinal));
        if (found is not { } c)
        {
            throw new PermanentNodeException("not_found", $"No country found for \"{p.Name.Trim()}\".");
        }
        var iso2 = c.Str("iso2Code");
        long population = 0;
        var pop = await Api.GetAsync(http, $"https://api.worldbank.org/v2/country/{Api.Q(iso2)}/indicator/SP.POP.TOTL?format=json&mrnev=1", "World Bank", ct);
        if (pop.ValueKind == JsonValueKind.Array && pop.GetArrayLength() > 1 && pop[1].ValueKind == JsonValueKind.Array && pop[1].GetArrayLength() > 0)
        {
            population = (long)pop[1][0].Num("value");
        }
        return new CountryOutput(c.Str("name"), c.Str("capitalCity"), population, c.GetProperty("region").Str("value").Trim(),
            Emoji(iso2), $"https://flagcdn.com/w320/{iso2.ToLowerInvariant()}.png", iso2, c.Str("id"), c.GetProperty("incomeLevel").Str("value"));
    }
}
