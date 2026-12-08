using Microsoft.Extensions.Logging;

namespace Area.Engine;

/// <summary>The loop both engine services run: one pass, then a wait, until the host stops.</summary>
public static class EngineLoop
{
    /// <param name="pass">One unit of work. Returns true when more work is already waiting, so the
    /// loop goes again at once instead of sleeping on a backlog.</param>
    public static async Task RunAsync(
        string name,
        Func<CancellationToken, Task<bool>> pass,
        TimeSpan idleDelay,
        TimeProvider clock,
        ILogger logger,
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var moreWaiting = false;
            try
            {
                moreWaiting = await pass(stoppingToken);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // An exception leaving ExecuteAsync stops the whole host. A database that is down
                // for a minute must not take the API with it: log, wait as usual, try again.
                logger.LogError(exception, "{Loop} pass failed, the next one starts in {Delay}.", name, idleDelay);
            }

            if (moreWaiting)
            {
                continue;
            }

            try
            {
                await Task.Delay(idleDelay, clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}
