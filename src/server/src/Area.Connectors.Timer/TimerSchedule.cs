using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;

namespace Area.Connectors.Timer;

public sealed record TimeOutput(
    [property: Description("Heure du déclenchement, au format ISO 8601")] string FiredAt,
    [property: Description("Date locale, au format AAAA-MM-JJ")] string Date,
    [property: Description("Jour de la semaine en anglais (monday, tuesday...)")] string Weekday);

internal static class Schedule
{
    public const string TimeMessage = "Le champ {0} doit être au format HH:mm, par exemple 08:30.";
    public const string TimePattern = @"^([01]\d|2[0-3]):[0-5]\d$";

    /// <summary>Looks the zone up; falls back to UTC when the image has no tzdata.</summary>
    public static TimeZoneInfo Zone(string? id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "Europe/Paris" : id);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static TimeOnly ParseTime(string time) =>
        TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture);

    public static TimeOutput Output(DateTimeOffset utcNow, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(utcNow, zone);
        return new TimeOutput(
            utcNow.ToString("O", CultureInfo.InvariantCulture),
            local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            local.DayOfWeek.ToString().ToLowerInvariant());
    }

    public static Task<PollResult> Result(TriggerEvent? e) =>
        Task.FromResult(new PollResult(e is null ? [] : [e], NextCursor: null));
}

public sealed record DailyAtParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(Schedule.TimePattern, ErrorMessage = Schedule.TimeMessage),
        Description("Heure locale au format HH:mm"), DefaultValue("08:00"), Display(Prompt = "08:00")] string Time,
    [property: Description("Fuseau horaire IANA (UTC si indisponible sur le serveur)"), DefaultValue("Europe/Paris")] string? Timezone = "Europe/Paris");

public sealed class DailyAtTrigger(TimeProvider clock) : Trigger<DailyAtParams, TimeOutput>
{
    public override string Type => "timer.daily_at";

    public override string Description => "Se déclenche une fois par jour à l'heure choisie.";

    protected override Task<PollResult> PollAsync(DailyAtParams p, TriggerContext ctx, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var zone = Schedule.Zone(p.Timezone);
        var output = Schedule.Output(now, zone);
        if (ctx.Manual)
        {
            return Schedule.Result(Event("manual:" + now.UtcTicks, output));
        }
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var due = TimeOnly.FromDateTime(local.DateTime) >= Schedule.ParseTime(p.Time);
        return Schedule.Result(due ? Event("daily:" + output.Date, output) : null);
    }
}

public sealed record WeeklyOnParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        AllowedValues("monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"),
        Description("Jour de la semaine"), DefaultValue("monday")] string Weekday,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(Schedule.TimePattern, ErrorMessage = Schedule.TimeMessage),
        Description("Heure locale au format HH:mm"), DefaultValue("08:00"), Display(Prompt = "08:00")] string Time,
    [property: Description("Fuseau horaire IANA (UTC si indisponible sur le serveur)"), DefaultValue("Europe/Paris")] string? Timezone = "Europe/Paris");

public sealed class WeeklyOnTrigger(TimeProvider clock) : Trigger<WeeklyOnParams, TimeOutput>
{
    public override string Type => "timer.weekly_on";

    public override string Description => "Se déclenche une fois par semaine, le jour et à l'heure choisis.";

    protected override Task<PollResult> PollAsync(WeeklyOnParams p, TriggerContext ctx, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var zone = Schedule.Zone(p.Timezone);
        var output = Schedule.Output(now, zone);
        if (ctx.Manual)
        {
            return Schedule.Result(Event("manual:" + now.UtcTicks, output));
        }
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var due = output.Weekday == p.Weekday.ToLowerInvariant()
            && TimeOnly.FromDateTime(local.DateTime) >= Schedule.ParseTime(p.Time);
        return Schedule.Result(due ? Event("weekly:" + output.Date, output) : null);
    }
}

public sealed record OnDateParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Date et heure au format ISO 8601, par exemple 2026-12-25T09:00"), Display(Prompt = "2026-12-25T09:00")] string At,
    [property: Description("Fuseau horaire IANA utilisé si la date n'en précise pas"), DefaultValue("Europe/Paris")] string? Timezone = "Europe/Paris");

public sealed class OnDateTrigger(TimeProvider clock) : Trigger<OnDateParams, TimeOutput>
{
    public override string Type => "timer.on_date";

    public override string Description => "Se déclenche une seule fois, à la date et l'heure choisies.";

    protected override Task<PollResult> PollAsync(OnDateParams p, TriggerContext ctx, CancellationToken ct)
    {
        var zone = Schedule.Zone(p.Timezone);
        if (!DateTimeOffset.TryParse(p.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            throw new PermanentNodeException(ValidationCodes.BadFormat, "The 'at' parameter is not a valid ISO 8601 date-time.");
        }
        // No explicit offset in the text: read it in the chosen zone instead of UTC.
        var hasOffset = p.At.EndsWith('Z') || System.Text.RegularExpressions.Regex.IsMatch(p.At, @"[+-]\d\d:?\d\d$");
        var at = hasOffset
            ? parsed
            : new DateTimeOffset(DateTime.SpecifyKind(parsed.DateTime, DateTimeKind.Unspecified), zone.GetUtcOffset(parsed.DateTime));

        var now = clock.GetUtcNow();
        var output = Schedule.Output(now, zone);
        if (ctx.Manual)
        {
            return Schedule.Result(Event("manual:" + now.UtcTicks, output));
        }
        return Schedule.Result(now >= at ? Event("on_date:" + at.UtcTicks, output) : null);
    }
}
