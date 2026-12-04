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
}
