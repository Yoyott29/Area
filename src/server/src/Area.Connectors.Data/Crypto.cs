using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record CoinParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(60, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Description("Identifiant CoinGecko de la crypto, par exemple bitcoin ou ethereum"), Display(Prompt = "bitcoin")] string Coin,
    [property: AllowedValues("eur", "usd", "gbp", ErrorMessage = "Le champ {0} doit valoir eur, usd ou gbp."), DefaultValue("eur"), Description("Devise de cotation : eur, usd ou gbp")] string Currency = "eur");

public sealed record CoinThresholdParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), StringLength(60, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Description("Identifiant CoinGecko de la crypto, par exemple bitcoin ou ethereum"), Display(Prompt = "bitcoin")] string Coin,
    [property: Required(ErrorMessage = ValidationMessages.Required), Description("Seuil (prix dans la devise choisie, ou pourcentage pour la variation 24 h)")] double Threshold,
    [property: AllowedValues("eur", "usd", "gbp", ErrorMessage = "Le champ {0} doit valoir eur, usd ou gbp."), DefaultValue("eur"), Description("Devise de cotation : eur, usd ou gbp")] string Currency = "eur");

public sealed record CoinOutput(
    [property: Description("Identifiant de la crypto")] string Coin,
    [property: Description("Devise")] string Currency,
    [property: Description("Prix actuel")] double Price,
    [property: Description("Variation sur 24 h, en %")] double Change24h);

internal static class CoinGecko
{
    public static async Task<CoinOutput> FetchAsync(IHttpClientFactory http, string coin, string currency, CancellationToken ct)
    {
        coin = coin.Trim().ToLowerInvariant();
        currency = currency.Trim().ToLowerInvariant();
        var json = await Api.GetAsync(http,
            $"https://api.coingecko.com/api/v3/simple/price?ids={Api.Q(coin)}&vs_currencies={currency}&include_24hr_change=true", "CoinGecko", ct);
        if (!json.TryGetProperty(coin, out var d) || d.ValueKind != System.Text.Json.JsonValueKind.Object || d.Num(currency) == 0 && !d.TryGetProperty(currency, out _))
        {
            throw new PermanentNodeException("not_found", $"CoinGecko does not know the coin \"{coin}\": use its CoinGecko id (bitcoin, ethereum...).");
        }
        return new CoinOutput(coin, currency, d.Num(currency), d.Num(currency + "_24h_change"));
    }
}

public abstract class CoinTrigger(IHttpClientFactory http, TimeProvider clock) : Trigger<CoinThresholdParams, CoinOutput>
{
    protected abstract bool Met(CoinOutput c, double threshold);
    protected abstract string Prefix { get; }
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(2);

    protected override async Task<PollResult> PollAsync(CoinThresholdParams p, TriggerContext ctx, CancellationToken ct)
    {
        var c = await CoinGecko.FetchAsync(http, p.Coin, p.Currency, ct);
        return Edge.Evaluate(ctx, clock, Met(c, p.Threshold), Prefix, null, c);
    }
}

public sealed class PriceAboveTrigger(IHttpClientFactory http, TimeProvider clock) : CoinTrigger(http, clock)
{
    public override string Type => "crypto.price_above";
    public override string Description => "Se déclenche quand le prix d'une crypto atteint ou dépasse le seuil.";
    protected override string Prefix => "above";
    protected override bool Met(CoinOutput c, double t) => c.Price >= t;
}

public sealed class PriceBelowTrigger(IHttpClientFactory http, TimeProvider clock) : CoinTrigger(http, clock)
{
    public override string Type => "crypto.price_below";
    public override string Description => "Se déclenche quand le prix d'une crypto descend au niveau du seuil ou en dessous.";
    protected override string Prefix => "below";
    protected override bool Met(CoinOutput c, double t) => c.Price <= t;
}

public sealed class Change24hAboveTrigger(IHttpClientFactory http, TimeProvider clock) : CoinTrigger(http, clock)
{
    public override string Type => "crypto.change_24h_above";
    public override string Description => "Se déclenche quand la variation sur 24 h d'une crypto atteint ou dépasse le pourcentage donné (négatif pour une baisse).";
    protected override string Prefix => "change";
    protected override bool Met(CoinOutput c, double t) => t >= 0 ? c.Change24h >= t : c.Change24h <= t;
}

public sealed class GetPriceReaction(IHttpClientFactory http) : Reaction<CoinParams, CoinOutput>
{
    public override string Type => "crypto.get_price";
    public override string Description => "Récupère le prix actuel d'une crypto et sa variation sur 24 h.";

    protected override Task<CoinOutput> ExecuteAsync(CoinParams p, ReactionContext ctx, CancellationToken ct) =>
        CoinGecko.FetchAsync(http, p.Coin, p.Currency, ct);
}
