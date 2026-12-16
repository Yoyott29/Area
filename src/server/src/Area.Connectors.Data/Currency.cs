using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Data;

internal static class Fx
{
    public const string Code = "^[A-Za-z]{3}$";
    public const string CodeMessage = "Le champ {0} doit être un code de devise à 3 lettres, par exemple EUR.";

    public static async Task<(double Rate, double Result, string Date)> ConvertAsync(IHttpClientFactory http, double amount, string from, string to, CancellationToken ct)
    {
        from = from.ToUpperInvariant();
        to = to.ToUpperInvariant();
        if (from == to)
        {
            return (1, amount, DateTime.UtcNow.ToString("yyyy-MM-dd"));
        }
        var json = await Api.GetAsync(http,
            $"https://api.frankfurter.dev/v1/latest?amount={Api.N(amount)}&base={from}&symbols={to}", "Frankfurter", ct);
        var result = json.TryGetProperty("rates", out var rates) ? rates.Num(to) : 0;
        if (result == 0 && amount != 0)
        {
            throw new PermanentNodeException("not_found", $"Frankfurter has no rate from {from} to {to}.");
        }
        return (amount == 0 ? 0 : result / amount, result, json.Str("date"));
    }
}

public sealed record RateParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), RegularExpression(Fx.Code, ErrorMessage = Fx.CodeMessage), Description("Devise de départ (code ISO), par exemple EUR"), Display(Prompt = "EUR")] string From,
    [property: Required(ErrorMessage = ValidationMessages.Required), RegularExpression(Fx.Code, ErrorMessage = Fx.CodeMessage), Description("Devise d'arrivée (code ISO), par exemple USD"), Display(Prompt = "USD")] string To,
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(0.000001, 1e12, ErrorMessage = ValidationMessages.Range), Description("Taux de change à comparer (1 unité de départ = X unités d'arrivée)")] double Threshold);

public sealed record RateOutput(
    [property: Description("Devise de départ")] string From,
    [property: Description("Devise d'arrivée")] string To,
    [property: Description("Taux de change actuel")] double Rate,
    [property: Description("Seuil configuré")] double Threshold,
    [property: Description("Date du taux")] string Date);

public abstract class RateTrigger(IHttpClientFactory http, TimeProvider clock) : Trigger<RateParams, RateOutput>
{
    protected abstract bool Above { get; }
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(30);

    protected override async Task<PollResult> PollAsync(RateParams p, TriggerContext ctx, CancellationToken ct)
    {
        var r = await Fx.ConvertAsync(http, 1, p.From, p.To, ct);
        var met = Above ? r.Rate >= p.Threshold : r.Rate <= p.Threshold;
        return Edge.Evaluate(ctx, clock, met, Above ? "above" : "below", null,
            new RateOutput(p.From.ToUpperInvariant(), p.To.ToUpperInvariant(), r.Rate, p.Threshold, r.Date));
    }
}

public sealed class RateAboveTrigger(IHttpClientFactory http, TimeProvider clock) : RateTrigger(http, clock)
{
    public override string Type => "currency.rate_above";
    public override string Description => "Se déclenche quand un taux de change atteint ou dépasse le seuil.";
    protected override bool Above => true;
}

public sealed class RateBelowTrigger(IHttpClientFactory http, TimeProvider clock) : RateTrigger(http, clock)
{
    public override string Type => "currency.rate_below";
    public override string Description => "Se déclenche quand un taux de change descend au niveau du seuil ou en dessous.";
    protected override bool Above => false;
}

public sealed record ConvertParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Range(0, 1e12, ErrorMessage = ValidationMessages.Range), Description("Montant à convertir")] double Amount,
    [property: Required(ErrorMessage = ValidationMessages.Required), RegularExpression(Fx.Code, ErrorMessage = Fx.CodeMessage), DefaultValue("EUR"), Description("Devise de départ (code ISO), par exemple EUR")] string From,
    [property: Required(ErrorMessage = ValidationMessages.Required), RegularExpression(Fx.Code, ErrorMessage = Fx.CodeMessage), DefaultValue("USD"), Description("Devise d'arrivée (code ISO), par exemple USD")] string To);

public sealed record ConvertOutput(
    [property: Description("Montant de départ")] double Amount,
    [property: Description("Devise de départ")] string From,
    [property: Description("Devise d'arrivée")] string To,
    [property: Description("Taux appliqué")] double Rate,
    [property: Description("Montant converti")] double Result,
    [property: Description("Date du taux")] string Date);

public sealed class ConvertReaction(IHttpClientFactory http) : Reaction<ConvertParams, ConvertOutput>
{
    public override string Type => "currency.convert";
    public override string Description => "Convertit un montant d'une devise à une autre (taux de la BCE).";

    protected override async Task<ConvertOutput> ExecuteAsync(ConvertParams p, ReactionContext ctx, CancellationToken ct)
    {
        var r = await Fx.ConvertAsync(http, p.Amount, p.From, p.To, ct);
        return new ConvertOutput(p.Amount, p.From.ToUpperInvariant(), p.To.ToUpperInvariant(), r.Rate, Math.Round(r.Result, 4), r.Date);
    }
}
