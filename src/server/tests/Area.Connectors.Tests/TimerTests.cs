using System.Text.Json;
using Area.Abstractions;
using Area.Connectors.Timer;

namespace Area.Connectors.Tests;

public class TimerTests
{
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<TriggerEvent> PollAt(string time, int minutes)
    {
        var trigger = new EveryXMinutesTrigger(new FixedClock(DateTimeOffset.Parse(time)));
        var parameters = JsonDocument.Parse($$"""{ "minutes": {{minutes}} }""").RootElement;
        var ctx = new TriggerContext(Guid.NewGuid(), Guid.NewGuid(), parameters, null, null!);

        var result = await trigger.PollAsync(ctx, CancellationToken.None);
        return Assert.Single(result.Events);
    }

    [Fact]
    public async Task Two_polls_in_the_same_slot_give_the_same_key()
    {
        var first = await PollAt("2026-12-04T10:01:00Z", 5);
        var second = await PollAt("2026-12-04T10:04:59Z", 5);

        Assert.Equal(first.Key, second.Key);
    }

    [Fact]
    public async Task The_next_slot_gives_a_new_key_and_the_slot_start_time()
    {
        var first = await PollAt("2026-12-04T10:04:59Z", 5);
        var next = await PollAt("2026-12-04T10:05:00Z", 5);

        Assert.NotEqual(first.Key, next.Key);
        Assert.Equal("2026-12-04T10:05:00.0000000+00:00", ((EveryXMinutesOutput)next.Output).FiredAt);
    }

    [Fact]
    public void Minutes_given_as_a_string_are_rejected()
    {
        var trigger = new EveryXMinutesTrigger(TimeProvider.System);

        Assert.NotEmpty(trigger.Validate(JsonDocument.Parse("""{ "minutes": "5" }""").RootElement));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1441)]
    public void Minutes_out_of_range_are_rejected(int minutes)
    {
        var trigger = new EveryXMinutesTrigger(TimeProvider.System);

        var error = Assert.Single(trigger.Validate(JsonDocument.Parse($$"""{ "minutes": {{minutes}} }""").RootElement));
        Assert.Equal("minutes", error.Path);
    }

    private static Task<PollResult> PollDailyAt(string time, string parameters, JsonElement? cursor)
    {
        var trigger = new EveryDayAtTrigger(new FixedClock(DateTimeOffset.Parse(time)));
        var ctx = new TriggerContext(Guid.NewGuid(), Guid.NewGuid(), JsonDocument.Parse(parameters).RootElement, cursor, null!);
        return trigger.PollAsync(ctx, CancellationToken.None);
    }

    [Fact]
    public async Task The_first_daily_poll_records_the_last_occurrence_and_fires_nothing()
    {
        // Created at 15:00 for a 09:30 schedule: today's 09:30 is already past and was not asked for.
        var first = await PollDailyAt("2026-12-04T15:00:00Z", """{ "hour": 9, "minute": 30 }""", null);

        Assert.Empty(first.Events);
        Assert.Equal(DateTimeOffset.Parse("2026-12-04T09:30:00Z").ToUnixTimeSeconds(), first.NextCursor!.Value.GetInt64());
    }

    [Fact]
    public async Task The_daily_trigger_fires_once_when_the_time_comes_and_not_again_that_day()
    {
        const string parameters = """{ "hour": 9, "minute": 30 }""";
        var seeded = await PollDailyAt("2026-12-04T15:00:00Z", parameters, null);

        var before = await PollDailyAt("2026-12-05T09:29:59Z", parameters, seeded.NextCursor);
        var due = await PollDailyAt("2026-12-05T09:30:00Z", parameters, before.NextCursor);
        var later = await PollDailyAt("2026-12-05T21:00:00Z", parameters, due.NextCursor);

        Assert.Empty(before.Events);
        var tick = Assert.Single(due.Events);
        Assert.Equal("2026-12-05T09:30:00.0000000+00:00", ((EveryDayAtOutput)tick.Output).FiredAt);
        Assert.Equal(DateTimeOffset.Parse("2026-12-05T09:30:00Z").ToUnixTimeSeconds().ToString(), tick.Key);
        Assert.Empty(later.Events);
    }

    [Fact]
    public async Task A_poll_that_comes_days_late_fires_once_for_the_latest_occurrence()
    {
        var cursor = JsonSerializer.SerializeToElement(DateTimeOffset.Parse("2026-12-01T00:00:00Z").ToUnixTimeSeconds());

        var result = await PollDailyAt("2026-12-04T08:00:00Z", """{ "hour": 0 }""", cursor);

        Assert.Equal("2026-12-04T00:00:00.0000000+00:00", ((EveryDayAtOutput)Assert.Single(result.Events).Output).FiredAt);
    }

    [Theory]
    [InlineData("""{ "minute": 5 }""", "hour")]
    [InlineData("""{ "hour": 24 }""", "hour")]
    [InlineData("""{ "hour": -1 }""", "hour")]
    [InlineData("""{ "hour": 8, "minute": 60 }""", "minute")]
    public void A_missing_or_out_of_range_time_of_day_is_rejected(string parameters, string path)
    {
        var trigger = new EveryDayAtTrigger(TimeProvider.System);

        Assert.Contains(trigger.Validate(JsonDocument.Parse(parameters).RootElement), e => e.Path == path);
    }
}
