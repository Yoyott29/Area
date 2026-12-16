using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record CountryCodeParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), RegularExpression("^[A-Za-z]{2}$", ErrorMessage = "Le champ {0} doit être un code pays à 2 lettres, par exemple FR."), DefaultValue("FR"), Description("Code pays ISO à 2 lettres, par exemple FR"), Display(Prompt = "FR")] string CountryCode);

public sealed record HolidayOutput(
    [property: Description("Nom du jour férié en anglais")] string Name,
    [property: Description("Nom du jour férié dans la langue locale")] string LocalName,
    [property: Description("Date, AAAA-MM-JJ")] string Date,
    [property: Description("Code pays")] string CountryCode,
    [property: Description("Nombre de jours avant le jour férié (0 : aujourd'hui)")] int DaysUntil);

internal static class Nager
{
    public static HolidayOutput Map(JsonElement h, DateOnly today)
    {
        var date = h.Str("date");
        var days = DateOnly.TryParse(date, CultureInfo.InvariantCulture, out var d) ? d.DayNumber - today.DayNumber : 0;
        return new HolidayOutput(h.Str("name"), h.Str("localName"), date, h.Str("countryCode"), days);
    }

    public static async Task<HolidayOutput?> NextAsync(IHttpClientFactory http, string country, DateOnly today, CancellationToken ct)
    {
        var list = await Api.GetAsync(http, $"https://date.nager.at/api/v3/NextPublicHolidays/{country.ToUpperInvariant()}", "Nager.Date", ct);
        return list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0 ? Map(list[0], today) : null;
    }
}

public sealed class PublicHolidayTodayTrigger(IHttpClientFactory http, TimeProvider clock) : Trigger<CountryCodeParams, HolidayOutput>
{
    public override string Type => "holidays.public_holiday_today";
    public override string Description => "Se déclenche le matin d'un jour férié dans le pays choisi.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromHours(1);

    protected override async Task<PollResult> PollAsync(CountryCodeParams p, TriggerContext ctx, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var cc = p.CountryCode.ToUpperInvariant();
        if (ctx.Manual)
        {
            // A test run describes the next holiday (today's, if there is one).
            var next = await Nager.NextAsync(http, cc, today, ct);
            return new PollResult(next is null ? [] : [Event("manual:" + clock.GetUtcNow().ToUnixTimeSeconds(), next)], null);
        }
        var year = await Api.GetAsync(http, $"https://date.nager.at/api/v3/PublicHolidays/{today.Year}/{cc}", "Nager.Date", ct);
        var iso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var events = year.ValueKind == JsonValueKind.Array
            ? year.EnumerateArray().Where(h => h.Str("date") == iso)
                .Select(h => Event($"holiday:{cc}:{iso}", Nager.Map(h, today))).Take(1).ToList()
            : [];
        return new PollResult(events, null);
    }
}

public sealed class NextHolidayReaction(IHttpClientFactory http, TimeProvider clock) : Reaction<CountryCodeParams, HolidayOutput>
{
    public override string Type => "holidays.next_holiday";
    public override string Description => "Récupère le prochain jour férié d'un pays.";

    protected override async Task<HolidayOutput> ExecuteAsync(CountryCodeParams p, ReactionContext ctx, CancellationToken ct) =>
        await Nager.NextAsync(http, p.CountryCode, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), ct)
            ?? throw new PermanentNodeException("not_found", $"No upcoming public holiday for {p.CountryCode.ToUpperInvariant()}.");
}
