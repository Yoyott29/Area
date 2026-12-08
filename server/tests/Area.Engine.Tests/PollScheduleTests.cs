using Area.Engine.Scheduling;
using Area.Infrastructure.Entities;

namespace Area.Engine.Tests;

public class PollScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData(true, -60, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, -600, false)]
    public void An_area_is_due_when_it_is_enabled_and_its_poll_time_has_come(bool enabled, int nextPollInSeconds, bool due)
    {
        var area = new AreaRow { Enabled = enabled, NextPollAt = Now.AddSeconds(nextPollInSeconds) };

        Assert.Equal(due, PollSchedule.IsDue(Now).Compile()(area));
    }

    [Fact]
    public void A_poll_on_time_moves_the_next_one_by_exactly_one_interval()
    {
        Assert.Equal(Now.AddMinutes(5), PollSchedule.Next(Now, FiveMinutes, Now));
    }

    [Fact]
    public void A_poll_picked_up_late_keeps_the_area_on_its_own_rhythm()
    {
        // Due at 10:00, picked up at 10:00:07: the next poll is 10:05, not 10:05:07.
        Assert.Equal(Now.AddMinutes(5), PollSchedule.Next(Now, FiveMinutes, Now.AddSeconds(7)));
    }

    [Fact]
    public void Polls_missed_while_the_server_was_down_are_skipped_not_replayed()
    {
        // Due at 10:00, server back at 11:02: one poll now, the next one at 11:05, not twelve in a row.
        Assert.Equal(Now.AddMinutes(65), PollSchedule.Next(Now, FiveMinutes, Now.AddMinutes(62)));
    }

    [Fact]
    public void A_pass_that_lands_exactly_on_a_later_slot_moves_past_it()
    {
        Assert.Equal(Now.AddMinutes(15), PollSchedule.Next(Now, FiveMinutes, Now.AddMinutes(10)));
    }

    [Fact]
    public void An_interval_of_zero_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PollSchedule.Next(Now, TimeSpan.Zero, Now));
    }
}
