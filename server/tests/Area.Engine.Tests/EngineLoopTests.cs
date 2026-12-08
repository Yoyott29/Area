using Microsoft.Extensions.Logging;

namespace Area.Engine.Tests;

public sealed class EngineLoopTests : IDisposable
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(5);

    // Only there to fail a broken test instead of hanging it; no assertion depends on it.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private readonly ManualClock _clock = new(DateTimeOffset.UnixEpoch);
    private readonly ListLogger<EngineLoopTests> _logger = new();
    private readonly CancellationTokenSource _stop = new();
    private int _passes;

    public void Dispose() => _stop.Dispose();

    [Fact]
    public async Task An_idle_pass_is_followed_by_the_configured_wait()
    {
        var loop = Run(_ => Task.FromResult(false));

        Assert.Equal(Idle, await NextWaitAsync());
        Assert.Equal(1, _passes);

        _clock.Advance(Idle);
        Assert.Equal(Idle, await NextWaitAsync());
        Assert.Equal(2, _passes);

        await StopAsync(loop);
    }

    [Fact]
    public async Task A_pass_that_reports_more_work_runs_again_without_waiting()
    {
        var loop = Run(_ => Task.FromResult(_passes < 3));

        await NextWaitAsync();

        Assert.Equal(3, _passes);
        await StopAsync(loop);
    }

    [Fact]
    public async Task A_failing_pass_is_logged_and_the_loop_carries_on_after_the_usual_wait()
    {
        var loop = Run(_ => _passes == 1 ? throw new InvalidOperationException("database down") : Task.FromResult(false));

        // It waits instead of spinning on the failure, then tries again.
        Assert.Equal(Idle, await NextWaitAsync());
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error && e.Exception is InvalidOperationException);

        _clock.Advance(Idle);
        await NextWaitAsync();
        Assert.Equal(2, _passes);
        await StopAsync(loop);
    }

    [Fact]
    public async Task Stopping_during_the_wait_ends_the_loop_without_an_exception()
    {
        var loop = Run(_ => Task.FromResult(false));
        await NextWaitAsync();

        await StopAsync(loop);

        Assert.True(loop.IsCompletedSuccessfully);
        Assert.Equal(1, _passes);
    }

    [Fact]
    public async Task Stopping_during_a_pass_ends_the_loop_without_an_exception_or_an_error_log()
    {
        var started = new TaskCompletionSource();
        var loop = Run(async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return false;
        });
        await started.Task.WaitAsync(Guard);

        await StopAsync(loop);

        Assert.True(loop.IsCompletedSuccessfully);
        Assert.DoesNotContain(_logger.Entries, e => e.Level >= LogLevel.Warning);
    }

    private Task Run(Func<CancellationToken, Task<bool>> pass) =>
        Task.Run(() => EngineLoop.RunAsync(
            "Test",
            ct =>
            {
                Interlocked.Increment(ref _passes);
                return pass(ct);
            },
            Idle,
            _clock,
            _logger,
            _stop.Token));

    private async Task<TimeSpan> NextWaitAsync() => await _clock.Waits.Reader.ReadAsync().AsTask().WaitAsync(Guard);

    private async Task StopAsync(Task loop)
    {
        await _stop.CancelAsync();
        await loop.WaitAsync(Guard);
    }
}
