using Area.Engine.Scheduling;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Area.Api.Health;

// Reads the heartbeat the hook scheduler already keeps, so it asks nothing of the database and starts
// nothing. Alive: a pass finished within the last few ticks, else the loop is stuck or its passes
// keep failing. Draining: the last pass queued something, or had nothing to queue. A pass that found
// due areas and could not queue any is degraded. No scheduler means the engine is off (not_configured);
// no finished pass yet is pending. Registered under HealthOpenApi.Scheduler.
public sealed class SchedulerHealthCheck(IServiceProvider services) : IHealthCheck
{
    private const int MissedTicks = 3;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var heartbeat = services.GetServices<IHostedService>().OfType<ISchedulerHeartbeat>().FirstOrDefault();
        if (heartbeat is null)
        {
            return Task.FromResult(HealthCheckResult.Healthy(HealthOpenApi.NotConfigured));
        }
        if (heartbeat.Last is not SchedulerBeat beat)
        {
            return Task.FromResult(HealthCheckResult.Healthy(HealthOpenApi.Pending));
        }

        var clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        if (clock.GetUtcNow() - beat.At > heartbeat.Tick * MissedTicks)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(HealthOpenApi.Down));
        }
        return Task.FromResult(beat.Pass is { Failed: > 0, Enqueued: 0 }
            ? HealthCheckResult.Degraded(HealthOpenApi.Degraded)
            : HealthCheckResult.Healthy(HealthOpenApi.Up));
    }
}
