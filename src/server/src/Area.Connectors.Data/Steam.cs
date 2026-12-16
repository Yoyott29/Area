using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record SteamAppParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range), Description("Identifiant du jeu sur Steam (visible dans l'adresse de sa page), par exemple 730")] int AppId,
    [property: RegularExpression("^[A-Za-z]{2}$", ErrorMessage = "Le champ {0} doit être un code pays à 2 lettres, par exemple fr."), DefaultValue("fr"), Description("Code pays de la boutique, qui détermine la devise, par exemple fr")] string Cc = "fr");

public sealed record SteamPriceDropParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range), Description("Identifiant du jeu sur Steam (visible dans l'adresse de sa page), par exemple 1245620")] int AppId,
    [property: Range(1, 100, ErrorMessage = ValidationMessages.Range), DefaultValue(10), Description("Réduction minimale en %")] int MinDiscount = 10,
    [property: RegularExpression("^[A-Za-z]{2}$", ErrorMessage = "Le champ {0} doit être un code pays à 2 lettres, par exemple fr."), DefaultValue("fr"), Description("Code pays de la boutique, qui détermine la devise, par exemple fr")] string Cc = "fr");

public sealed record SteamNewsParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range), Description("Identifiant du jeu sur Steam (visible dans l'adresse de sa page), par exemple 730")] int AppId);

public sealed record SteamNewsOutput(
    [property: Description("Titre de l'actualité")] string Title,
    [property: Description("Adresse de l'actualité")] string Url,
    [property: Description("Auteur")] string Author,
    [property: Description("Début du texte (500 caractères au plus)")] string Contents,
    [property: Description("Date de publication (ISO 8601, UTC)")] string Date,
    [property: Description("Source de l'actualité")] string Feed,
    [property: Description("Identifiant du jeu")] int AppId);

public sealed record SteamGameOutput(
    [property: Description("Nom du jeu")] string Name,
    [property: Description("Identifiant du jeu")] int AppId,
    [property: Description("Prix actuel en nombre (0 si gratuit)")] double Price,
    [property: Description("Prix actuel formaté, avec la devise")] string PriceText,
    [property: Description("Prix avant réduction en nombre")] double InitialPrice,
    [property: Description("Réduction en %")] int Discount,
    [property: Description("Adresse de la page du jeu")] string Url);

internal static class Steam
{
    public static async Task<SteamGameOutput> GameAsync(IHttpClientFactory http, int appId, string cc, CancellationToken ct)
    {
        var json = await Api.GetAsync(http,
            $"https://store.steampowered.com/api/appdetails?appids={appId}&cc={Api.Q(cc)}&filters=price_overview,basic", "Steam", ct);
        if (!json.TryGetProperty(appId.ToString(CultureInfo.InvariantCulture), out var app) || !app.TryGetProperty("success", out var ok)
            || ok.ValueKind != JsonValueKind.True || !app.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            throw new PermanentNodeException("not_found", $"Steam has no game with the id {appId}.");
        }
        var url = $"https://store.steampowered.com/app/{appId}";
        if (!data.TryGetProperty("price_overview", out var price) || price.ValueKind != JsonValueKind.Object)
        {
            return new SteamGameOutput(data.Str("name"), appId, 0, "Gratuit ou indisponible", 0, 0, url);
        }
        return new SteamGameOutput(data.Str("name"), appId, price.Num("final") / 100, price.Str("final_formatted"),
            price.Num("initial") / 100, (int)price.Num("discount_percent"), url);
    }
}

public sealed class SteamNewNewsTrigger(IHttpClientFactory http) : Trigger<SteamNewsParams, SteamNewsOutput>
{
    public override string Type => "steam.new_news";
    public override string Description => "Se déclenche à chaque nouvelle actualité publiée pour un jeu Steam.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(10);

    protected override async Task<PollResult> PollAsync(SteamNewsParams p, TriggerContext ctx, CancellationToken ct)
    {
        var json = await Api.GetAsync(http,
            $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={p.AppId}&count=10&maxlength=500", "Steam", ct);
        var items = json.TryGetProperty("appnews", out var n) && n.TryGetProperty("newsitems", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().OrderByDescending(i => i.Num("date")).Take(10)
                .Select(i => Event("news:" + i.Str("gid"), new SteamNewsOutput(i.Str("title"), i.Str("url"), i.Str("author"), i.Str("contents"),
                    Api.Iso(DateTimeOffset.FromUnixTimeSeconds((long)i.Num("date"))), i.Str("feedlabel"), p.AppId))).ToList()
            : [];
        return new PollResult(items, null);
    }
}

public sealed class SteamPriceDropTrigger(IHttpClientFactory http, TimeProvider clock) : Trigger<SteamPriceDropParams, SteamGameOutput>
{
    public override string Type => "steam.price_drop";
    public override string Description => "Se déclenche quand un jeu Steam passe en promotion au-dessus d'une réduction minimale.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(30);

    protected override async Task<PollResult> PollAsync(SteamPriceDropParams p, TriggerContext ctx, CancellationToken ct)
    {
        var game = await Steam.GameAsync(http, p.AppId, p.Cc, ct);
        return Edge.Evaluate(ctx, clock, game.Discount >= p.MinDiscount, "sale", null, game);
    }
}

public sealed class GetGameReaction(IHttpClientFactory http) : Reaction<SteamAppParams, SteamGameOutput>
{
    public override string Type => "steam.get_game";
    public override string Description => "Récupère le nom, le prix et la réduction d'un jeu Steam.";

    protected override Task<SteamGameOutput> ExecuteAsync(SteamAppParams p, ReactionContext ctx, CancellationToken ct) =>
        Steam.GameAsync(http, p.AppId, p.Cc, ct);
}
