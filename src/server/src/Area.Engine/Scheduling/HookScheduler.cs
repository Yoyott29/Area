using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Area.Engine.Scheduling;

/// <summary>What one scheduler pass did.</summary>
public sealed record SchedulerPass(int Due, int Enqueued, int Skipped, int Failed);

/// <summary>The last pass that finished, and when.</summary>
public sealed record SchedulerBeat(DateTimeOffset At, SchedulerPass Pass);

/// <summary>What /health reads to tell that the scheduler is alive and keeping up.</summary>
public interface ISchedulerHeartbeat
{
    /// <summary>Null until the first pass has finished.</summary>
    SchedulerBeat? Last { get; }

    /// <summary>How long the scheduler waits between two passes, so a reader knows how late is late.</summary>
    TimeSpan Tick { get; }
}

/// <summary>
/// Finds the areas whose poll time has come and queues one poll run for each. It never polls a
/// trigger itself: the run worker does, so a slow third-party API cannot hold up the other areas.
/// Every replica may run it; the claim in the database decides which one queues a given tick.
/// </summary>
public sealed class HookScheduler(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<EngineOptions> options,
    ILogger<HookScheduler> logger) : BackgroundService, ISchedulerHeartbeat
{
    private volatile SchedulerBeat? _last;

    public SchedulerBeat? Last => _last;

    public TimeSpan Tick => TimeSpan.FromSeconds(options.Value.SchedulerTickSeconds);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        EngineLoop.RunAsync(
            nameof(HookScheduler),
            async ct => MoreWaiting(await PassAsync(ct)),
            Tick,
            clock,
            logger,
            stoppingToken);

    public async Task<SchedulerPass> PassAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISchedulerStore>();
        var now = clock.GetUtcNow();
        var due = await store.FindDueAsync(now, options.Value.BatchSize, ct);

        int enqueued = 0, skipped = 0, failed = 0;
        foreach (var area in due)
        {
            var next = PollSchedule.Next(area.NextPollAt, TimeSpan.FromSeconds(area.PollIntervalSeconds), now);
            try
            {
                if (await store.TryClaimAsync(area, next, now, ct))
                {
                    enqueued++;
                }
                else
                {
                    skipped++;
                    logger.LogDebug(
                        "Area {AreaId}: the poll due at {DueAt} was claimed elsewhere or the area changed, skipped.",
                        area.Id,
                        area.NextPollAt);
                }
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                // The area keeps its old next_poll_at, so it is due again on the next pass.
                failed++;
                logger.LogWarning(exception, "Area {AreaId}: could not claim the poll due at {DueAt}.", area.Id, area.NextPollAt);
            }
        }

        if (skipped > 0 || failed > 0)
        {
            logger.LogInformation(
                "Scheduler pass: {Enqueued} queued, {Skipped} skipped, {Failed} failed out of {Due} due areas.",
                enqueued,
                skipped,
                failed,
                due.Count);
        }

        var pass = new SchedulerPass(due.Count, enqueued, skipped, failed);
        _last = new SchedulerBeat(clock.GetUtcNow(), pass);
        return pass;
    }

    // A full batch means more areas may be waiting. Without a single success, going again at
    // once would only repeat the same failures as fast as the database answers.
    private bool MoreWaiting(SchedulerPass pass) => pass.Due == options.Value.BatchSize && pass.Enqueued > 0;
}
