using Area.Engine.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Area.Engine.Tests;

public class HookSchedulerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private readonly FakeSchedulerStore _store = new();
    private readonly ListLogger<HookScheduler> _logger = new();
    private readonly ManualClock _clock = new(Now);

    [Fact]
    public async Task A_due_area_gets_one_run_and_its_next_poll_one_interval_later()
    {
        var area = _store.Add(nextPollAt: Now.AddMinutes(-1), pollIntervalSeconds: 300);

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(new SchedulerPass(Due: 1, Enqueued: 1, Skipped: 0, Failed: 0), pass);
        Assert.Equal((area.Id, Now.AddMinutes(-1), Now), Assert.Single(_store.Runs));
        Assert.Equal(Now.AddMinutes(4), area.NextPollAt);
    }

    [Fact]
    public async Task Areas_that_are_disabled_or_not_yet_due_are_left_alone()
    {
        var later = _store.Add(nextPollAt: Now.AddSeconds(1));
        var disabled = _store.Add(nextPollAt: Now.AddMinutes(-10), enabled: false);

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(0, pass.Due);
        Assert.Empty(_store.Runs);
        Assert.Equal(Now.AddSeconds(1), later.NextPollAt);
        Assert.Equal(Now.AddMinutes(-10), disabled.NextPollAt);
    }

    [Fact]
    public async Task The_interval_saved_on_the_area_sets_the_next_poll()
    {
        // A trigger's DefaultPollInterval only seeds poll_interval_seconds when the area is saved.
        // From then on the saved value is what counts, so a user who chose ten minutes gets ten.
        var area = _store.Add(nextPollAt: Now, pollIntervalSeconds: 600);

        await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(Now.AddMinutes(10), area.NextPollAt);
    }

    [Fact]
    public async Task An_area_overdue_by_many_intervals_gets_one_run_not_one_per_missed_interval()
    {
        var area = _store.Add(nextPollAt: Now.AddMinutes(-62), pollIntervalSeconds: 300);
        var scheduler = Scheduler();

        await scheduler.PassAsync(CancellationToken.None);
        var again = await scheduler.PassAsync(CancellationToken.None);

        Assert.Single(_store.Runs);
        Assert.Equal(0, again.Due);
        Assert.Equal(Now.AddMinutes(3), area.NextPollAt);
    }

    [Fact]
    public async Task A_tick_another_replica_claimed_first_is_skipped_and_logged()
    {
        var taken = _store.Add(nextPollAt: Now.AddMinutes(-2));
        var free = _store.Add(nextPollAt: Now.AddMinutes(-1));
        _store.BeforeClaim = row =>
        {
            if (row.Id == taken.Id)
            {
                row.NextPollAt = Now.AddMinutes(3);
            }
        };

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(new SchedulerPass(Due: 2, Enqueued: 1, Skipped: 1, Failed: 0), pass);
        Assert.Equal([free.Id], _store.Runs.Select(r => r.AreaId));
        Assert.Contains(_logger.Entries, e => e.Message.Contains(taken.Id.ToString(), StringComparison.Ordinal)
            && e.Message.Contains("skipped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_area_disabled_after_it_was_read_is_not_queued()
    {
        var area = _store.Add(nextPollAt: Now.AddMinutes(-1));
        _store.BeforeClaim = row => row.Enabled = false;

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(1, pass.Skipped);
        Assert.Empty(_store.Runs);
        Assert.Equal(Now.AddMinutes(-1), area.NextPollAt);
    }

    [Fact]
    public async Task A_claim_that_throws_is_logged_and_the_other_areas_are_still_claimed()
    {
        var broken = _store.Add(nextPollAt: Now.AddMinutes(-2));
        var fine = _store.Add(nextPollAt: Now.AddMinutes(-1));
        _store.BeforeClaim = row =>
        {
            if (row.Id == broken.Id)
            {
                throw new InvalidOperationException("connection reset");
            }
        };

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(new SchedulerPass(Due: 2, Enqueued: 1, Skipped: 0, Failed: 1), pass);
        Assert.Equal([fine.Id], _store.Runs.Select(r => r.AreaId));
        Assert.Equal(Now.AddMinutes(-2), broken.NextPollAt);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning && e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task The_heartbeat_is_empty_until_a_pass_finishes_then_holds_that_pass_and_its_time()
    {
        _store.Add(nextPollAt: Now.AddMinutes(-1));
        var scheduler = Scheduler();
        Assert.Null(scheduler.Last);

        var pass = await scheduler.PassAsync(CancellationToken.None);

        Assert.Equal(new SchedulerBeat(Now, pass), scheduler.Last);
        Assert.Equal(TimeSpan.FromSeconds(5), scheduler.Tick);
    }

    [Fact]
    public async Task A_full_batch_is_followed_at_once_by_another_pass()
    {
        for (var i = 0; i < 5; i++)
        {
            _store.Add(nextPollAt: Now.AddMinutes(-1 - i));
        }

        var scheduler = Scheduler(batchSize: 2);
        await scheduler.StartAsync(CancellationToken.None);
        await _clock.Waits.Reader.ReadAsync().AsTask().WaitAsync(Guard);

        // Passes of 2, 2 and 1 area: the backlog is drained before the first wait.
        Assert.Equal(5, _store.Runs.Count);
        await scheduler.StopAsync(CancellationToken.None);
        Assert.True(scheduler.ExecuteTask?.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_full_batch_where_every_claim_failed_waits_instead_of_spinning()
    {
        _store.Add(nextPollAt: Now.AddMinutes(-1));
        var claims = 0;
        _store.BeforeClaim = _ =>
        {
            claims++;
            throw new InvalidOperationException("database read-only");
        };

        var scheduler = Scheduler(batchSize: 1);
        await scheduler.StartAsync(CancellationToken.None);
        var wait = await _clock.Waits.Reader.ReadAsync().AsTask().WaitAsync(Guard);

        Assert.Equal(1, claims);
        Assert.Equal(TimeSpan.FromSeconds(5), wait);
        await scheduler.StopAsync(CancellationToken.None);
        Assert.True(scheduler.ExecuteTask?.IsCompletedSuccessfully);
    }

    private HookScheduler Scheduler(int batchSize = 20)
    {
        var services = new ServiceCollection().AddSingleton<ISchedulerStore>(_store).BuildServiceProvider();
        return new HookScheduler(
            services.GetRequiredService<IServiceScopeFactory>(),
            _clock,
            Options.Create(new EngineOptions { BatchSize = batchSize }),
            _logger);
    }
}
