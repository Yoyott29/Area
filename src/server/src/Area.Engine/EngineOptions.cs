namespace Area.Engine;

/// <summary>
/// Engine settings, read from the "Engine" configuration section (Engine__BatchSize in an
/// environment variable). The defaults are the values the architecture page states.
/// </summary>
public sealed class EngineOptions
{
    public const string Section = "Engine";

    /// <summary>How long the hook scheduler waits between two passes over the due areas.</summary>
    public int SchedulerTickSeconds { get; set; } = 5;

    /// <summary>How many due areas one scheduler pass claims at most.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>How long the run worker waits when no run is due.</summary>
    public int WorkerTickSeconds { get; set; } = 2;

    /// <summary>Upper bound of one trigger poll, so one slow API cannot hold the worker.</summary>
    public int NodeTimeoutSeconds { get; set; } = 15;

    public RetryOptions Retry { get; set; } = new();

    internal bool IsValid() =>
        SchedulerTickSeconds > 0 && BatchSize > 0 && WorkerTickSeconds > 0 && NodeTimeoutSeconds > 0
        && Retry.MaxAttempts > 0 && Retry.BaseDelaySeconds > 0 && Retry.Factor >= 1 && Retry.Jitter is >= 0 and < 1;
}

/// <summary>Waits of BaseDelaySeconds, then times Factor at each attempt: 5 s, 15 s, 45 s by default.</summary>
public sealed class RetryOptions
{
    /// <summary>Attempts in total, the first one included. The run is dead-lettered after the last.</summary>
    public int MaxAttempts { get; set; } = 4;

    public int BaseDelaySeconds { get; set; } = 5;

    public double Factor { get; set; } = 3;

    /// <summary>Share by which a wait may move either way, so runs that failed together do not retry together.</summary>
    public double Jitter { get; set; } = 0.2;

    /// <summary>These options with the number of attempts an automation chose; the delays stay the server's.</summary>
    public RetryOptions For(int? maxAttempts) => maxAttempts is not { } chosen
        ? this
        : new RetryOptions { MaxAttempts = chosen, BaseDelaySeconds = BaseDelaySeconds, Factor = Factor, Jitter = Jitter };
}
