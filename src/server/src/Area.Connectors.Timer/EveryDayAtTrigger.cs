using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Timer;

public sealed record EveryDayAtParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(0, 23, ErrorMessage = ValidationMessages.Range), Description("Heure du déclenchement, de 0 à 23, en UTC")] int Hour,
    [property: Range(0, 59, ErrorMessage = ValidationMessages.Range), Description("Minute du déclenchement, de 0 à 59")] int Minute = 0);

public sealed record EveryDayAtOutput(
    [property: Description("Heure du déclenchement, au format ISO 8601")] string FiredAt);

/// <summary>
/// Fires once a day at a fixed UTC time. The first poll only records the latest past occurrence:
/// a workflow created at 15:00 for a 09:00 schedule waits for tomorrow instead of firing at once.
/// </summary>
public sealed class EveryDayAtTrigger(TimeProvider clock) : Trigger<EveryDayAtParams, EveryDayAtOutput>
{
    private const long SecondsPerDay = 24 * 60 * 60;

    public override string Type => "timer.every_day_at";

    public override string Description => "Se déclenche chaque jour à l'heure indiquée (UTC).";

    protected override Task<PollResult> PollAsync(EveryDayAtParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        // The latest occurrence at or before now. A poll that comes late still finds it, and several
        // polls between two occurrences find the same one, which the cursor then refuses.
        var offset = parameters.Hour * 3600L + parameters.Minute * 60L;
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var latest = (now - offset) / SecondsPerDay * SecondsPerDay + offset;
        if (latest > now)
        {
            latest -= SecondsPerDay;
        }

        long? cursor = ctx.Cursor is { ValueKind: JsonValueKind.Number } stored && stored.TryGetInt64(out var seen) ? seen : null;
        if (cursor is not null && latest > cursor)
        {
            var firedAt = DateTimeOffset.FromUnixTimeSeconds(latest).ToString("O", CultureInfo.InvariantCulture);
            var tick = Event(latest.ToString(CultureInfo.InvariantCulture), new EveryDayAtOutput(firedAt));
            return Task.FromResult(new PollResult([tick], JsonSerializer.SerializeToElement(latest)));
        }

        return Task.FromResult(new PollResult([], JsonSerializer.SerializeToElement(cursor ?? latest)));
    }
}
