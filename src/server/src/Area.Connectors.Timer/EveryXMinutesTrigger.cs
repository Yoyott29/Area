using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Area.Abstractions;

namespace Area.Connectors.Timer;

public sealed record EveryXMinutesParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, 1440, ErrorMessage = ValidationMessages.Range), Description("Intervalle en minutes")] int Minutes);

public sealed record EveryXMinutesOutput(
    [property: Description("Heure du déclenchement, au format ISO 8601")] string FiredAt);

public sealed class EveryXMinutesTrigger(TimeProvider clock) : Trigger<EveryXMinutesParams, EveryXMinutesOutput>
{
    public override string Type => "timer.every_x_minutes";

    public override string Description => "Se déclenche toutes les X minutes.";

    protected override Task<PollResult> PollAsync(EveryXMinutesParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        // Time is cut into slots of X minutes. The event key is the start of the current slot,
        // so polling several times in the same slot fires only once (the engine dedups by key).
        var period = parameters.Minutes * 60L;
        var slotStart = clock.GetUtcNow().ToUnixTimeSeconds() / period * period;
        var firedAt = DateTimeOffset.FromUnixTimeSeconds(slotStart).ToString("O", CultureInfo.InvariantCulture);

        var key = ctx.Manual ? "manual:" + clock.GetUtcNow().UtcTicks : slotStart.ToString(CultureInfo.InvariantCulture);
        var tick = Event(key, new EveryXMinutesOutput(firedAt));
        return Task.FromResult(new PollResult([tick], NextCursor: null));
    }
}
